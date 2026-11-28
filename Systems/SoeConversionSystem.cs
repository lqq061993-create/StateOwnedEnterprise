using Colossal.Serialization.Entities;
using Game;
using Game.Buildings;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Economy;
using Game.Simulation;
using Game.Tools;
using StateOwnedEnterprise.Logic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.Scripting;

namespace StateOwnedEnterprise.Systems
{
    internal enum SoeActionKind : byte
    {
        Convert = 1,
        Revert = 2,
        CompanyToSoe = 3,
        SoeToCompany = 4,
        TreasuryToSoe = 5,
        SoeToTreasury = 6,
        SetCustomMaxWorkers = 7,
        SetAutoRemit = 8,
        SetAutoSubsidy = 9,
        ConfirmPendingRemit = 10,
        SetPolicyFlag = 11,
        SetMinWage = 12,
    }

    internal struct SoeQueuedAction
    {
        public SoeActionKind Kind;
        public Entity Target;
        public long Amount;
        public int IntArg;
        public bool BoolArg;
    }

    /// <summary>
    /// 国企操作统一执行队列（转国企 / 转回私营 / 三方账户互转 / 自定义编制 / 国库与政策开关）。
    /// 所有来自 Cohtml UI 回调的请求仅入队，在 UIUpdate / GameSimulation 阶段由 FlushPending() 安全冲刷，
    /// 彻底避免在 Cohtml 原生回调栈内触发 Unity ECS 结构性变更。
    /// </summary>
    [Preserve]
    public partial class SoeConversionSystem : GameSystemBase
    {
        private CitySystem m_CitySystem;
        private NativeQueue<SoeQueuedAction> m_ActionQueue;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_CitySystem = World.GetOrCreateSystemManaged<CitySystem>();
            m_ActionQueue = new NativeQueue<SoeQueuedAction>(Allocator.Persistent);
        }

        [Preserve]
        protected override void OnDestroy()
        {
            if (m_ActionQueue.IsCreated) m_ActionQueue.Dispose();
            base.OnDestroy();
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            while (m_ActionQueue.IsCreated && m_ActionQueue.Count > 0) m_ActionQueue.TryDequeue(out _);
        }

        public bool HasPendingActions => m_ActionQueue.IsCreated && m_ActionQueue.Count > 0;

        public void RequestConvert(Entity entity) => Enqueue(new SoeQueuedAction { Kind = SoeActionKind.Convert, Target = entity });
        public void RequestRevert(Entity entity) => Enqueue(new SoeQueuedAction { Kind = SoeActionKind.Revert, Target = entity });

        public void RequestCompanyCashTransfer(Entity target, bool toSoe, long amount)
        {
            if (target == Entity.Null || amount <= 0L) return;
            Enqueue(new SoeQueuedAction
            {
                Kind = toSoe ? SoeActionKind.CompanyToSoe : SoeActionKind.SoeToCompany,
                Target = target,
                Amount = amount,
            });
        }

        public void RequestTreasurySoeTransfer(Entity target, bool toSoe, long amount)
        {
            if (target == Entity.Null || amount <= 0L) return;
            Enqueue(new SoeQueuedAction
            {
                Kind = toSoe ? SoeActionKind.TreasuryToSoe : SoeActionKind.SoeToTreasury,
                Target = target,
                Amount = amount,
            });
        }

        public void RequestSetCustomMaxWorkers(Entity target, int maxWorkers)
        {
            if (target == Entity.Null) return;
            Enqueue(new SoeQueuedAction
            {
                Kind = SoeActionKind.SetCustomMaxWorkers,
                Target = target,
                IntArg = maxWorkers,
            });
        }

        public void RequestSetTreasuryFlag(byte flag, bool value)
        {
            Enqueue(new SoeQueuedAction
            {
                Kind = flag == SoeTreasury.FlagAutoRemit ? SoeActionKind.SetAutoRemit : SoeActionKind.SetAutoSubsidy,
                BoolArg = value,
            });
        }

        public void RequestConfirmPendingRemit() => Enqueue(new SoeQueuedAction { Kind = SoeActionKind.ConfirmPendingRemit });

        public void RequestSetPolicyFlag(int flag, bool enabled)
        {
            Enqueue(new SoeQueuedAction
            {
                Kind = SoeActionKind.SetPolicyFlag,
                IntArg = flag,
                BoolArg = enabled,
            });
        }

        public void RequestSetMinWage(int minWage)
        {
            Enqueue(new SoeQueuedAction
            {
                Kind = SoeActionKind.SetMinWage,
                IntArg = minWage,
            });
        }

        private void Enqueue(SoeQueuedAction action)
        {
            if (!m_ActionQueue.IsCreated) return;
            m_ActionQueue.Enqueue(action);
        }

        [Preserve]
        protected override void OnUpdate()
        {
            FlushPending();
        }

        public bool FlushPending()
        {
            if (!m_ActionQueue.IsCreated || m_ActionQueue.Count == 0) return false;

            Entity city = m_CitySystem.City;
            if (city == Entity.Null) return false;
            SoeTreasuryInitSystem.EnsureInitialized(EntityManager, city);
            if (!EntityManager.HasComponent<SoeTreasury>(city)) return false;

            bool processed = false;
            while (m_ActionQueue.Count > 0)
            {
                if (!m_ActionQueue.TryDequeue(out SoeQueuedAction action)) break;
                processed = true;
                switch (action.Kind)
                {
                    case SoeActionKind.Convert:
                        Convert(action.Target, city);
                        break;
                    case SoeActionKind.Revert:
                        Revert(action.Target, city);
                        break;
                    case SoeActionKind.CompanyToSoe:
                        TransferCompanyCash(action.Target, true, action.Amount, city);
                        break;
                    case SoeActionKind.SoeToCompany:
                        TransferCompanyCash(action.Target, false, action.Amount, city);
                        break;
                    case SoeActionKind.TreasuryToSoe:
                        TransferTreasurySoe(action.Target, true, action.Amount, city);
                        break;
                    case SoeActionKind.SoeToTreasury:
                        TransferTreasurySoe(action.Target, false, action.Amount, city);
                        break;
                    case SoeActionKind.SetCustomMaxWorkers:
                        SetCustomMaxWorkers(action.Target, action.IntArg, city);
                        break;
                    case SoeActionKind.SetAutoRemit:
                        SetTreasuryFlag(city, SoeTreasury.FlagAutoRemit, action.BoolArg);
                        break;
                    case SoeActionKind.SetAutoSubsidy:
                        SetTreasuryFlag(city, SoeTreasury.FlagAutoSubsidy, action.BoolArg);
                        break;
                    case SoeActionKind.ConfirmPendingRemit:
                        ConfirmPendingRemit(city);
                        break;
                    case SoeActionKind.SetPolicyFlag:
                        SetPolicyFlag(city, action.IntArg, action.BoolArg);
                        break;
                    case SoeActionKind.SetMinWage:
                        SetMinWage(city, action.IntArg);
                        break;
                }
            }
            return processed;
        }

        private void Convert(Entity entity, Entity city)
        {
            EntityManager em = EntityManager;
            if (entity == Entity.Null || !em.Exists(entity) || em.HasComponent<Deleted>(entity)
                || em.HasComponent<Destroyed>(entity) || em.HasComponent<Temp>(entity))
                return;

            Entity company = entity;
            if (!em.HasComponent<CompanyData>(company))
            {
                if (!em.HasComponent<Building>(entity)) return;
                company = SoeCompanyLookup.FindCompanyOfBuilding(em, entity);
                if (company == Entity.Null) return;
            }

            if (!SoeCompanyLookup.IsOperatingCompany(em, company, out Entity building)) return;
            if (em.HasComponent<Temp>(building) || em.HasComponent<Destroyed>(building)) return;
            if (em.HasComponent<SoeBuildingOwned>(building)) return;

            SoeBuildingOwned owned = SoeBuildingOwned.CreateDefault(company, SoeClock.GetCurrentDay(World));
            if (Mod.Settings != null)
            {
                int div = Mod.Settings.DefaultDividendRate;
                if (div < 0) div = 0;
                if (div > 100) div = 100;
                owned.m_DividendRate = (byte)div;

                int wage = Mod.Settings.DefaultWageMultiplierPercent * 100;
                if (wage < 5000) wage = 5000;
                if (wage > 20000) wage = 20000;
                owned.m_WageMultiplier = (ushort)wage;

                int tol = Mod.Settings.LossToleranceDays;
                if (tol < 1) tol = 1;
                if (tol > 255) tol = 255;
                owned.m_LossToleranceDays = (byte)tol;
            }

            owned.CaptureStatistics(em.GetComponentData<CompanyStatisticData>(company));

            em.AddComponentData(building, owned);
            if (!em.HasComponent<SoeEnterpriseEmployment>(building))
            {
                SoeEnterpriseEmployment employment = SoeEnterpriseEmployment.CreateDefault();
                employment.m_VanillaMaxWorkers = ReadVanillaMaxWorkers(em, company);
                em.AddComponentData(building, employment);
            }
            else
            {
                // 旧存档补快照：只在尚未记录时写入，绝不覆盖已有快照
                SoeEnterpriseEmployment employment = em.GetComponentData<SoeEnterpriseEmployment>(building);
                if (employment.m_VanillaMaxWorkers == 0)
                {
                    employment.m_VanillaMaxWorkers = ReadVanillaMaxWorkers(em, company);
                    em.SetComponentData(building, employment);
                }
            }
            SoeEmploymentSystem.SnapshotEmployeesToRoster(em, building, company);
            SoeCompanyLookup.EnsureCompanyTag(em, company, building);

            SoeLedger.Append(em, city, SoeLedgerEntry.KindConvert,
                SoeLedgerEntry.ScopeCompany, building, 0L, owned.m_Balance);
        }

        private void Revert(Entity entity, Entity city)
        {
            EntityManager em = EntityManager;
            if (!TryResolveOwnedBuilding(em, entity, out Entity building)) return;

            SoeBuildingOwned owned = em.GetComponentData<SoeBuildingOwned>(building);
            SoeTreasury treasury = em.GetComponentData<SoeTreasury>(city);
            long returned = System.Math.Max(0L, owned.m_Balance);
            if (!TransferMath.TryAdd(treasury.m_Balance, returned, out long nextBalance))
            {
                Mod.Log?.Warn($"[SOE] privatization deferred for building {building.Index}: treasury is full");
                return;
            }

            treasury.m_Balance = nextBalance;
            treasury.m_LifetimeRemitted = SafeAdd(treasury.m_LifetimeRemitted, returned);
            em.SetComponentData(city, treasury);
            SoeLedger.Append(em, city, SoeLedgerEntry.KindRevert,
                SoeLedgerEntry.ScopeTreasury, building, returned, treasury.m_Balance);

            // 交还原版自由雇佣/解雇：先恢复接管前的编制上限，再清除模组私有效率修正
            if (em.HasComponent<SoeEnterpriseEmployment>(building))
            {
                SoeEnterpriseEmployment employment = em.GetComponentData<SoeEnterpriseEmployment>(building);
                if (employment.m_VanillaMaxWorkers > 0 && em.HasComponent<WorkProvider>(owned.m_Company))
                {
                    WorkProvider wp = em.GetComponentData<WorkProvider>(owned.m_Company);
                    if (wp.m_MaxWorkers != employment.m_VanillaMaxWorkers)
                    {
                        wp.m_MaxWorkers = employment.m_VanillaMaxWorkers;
                        em.SetComponentData(owned.m_Company, wp);
                    }
                }
            }
            SoeEfficiency.Remove(em, building);

            em.RemoveComponent<SoeBuildingOwned>(building);
            if (em.HasComponent<SoeEnterpriseEmployment>(building))
                em.RemoveComponent<SoeEnterpriseEmployment>(building);
            if (em.HasBuffer<SoeProtectedEmployee>(building))
                em.RemoveComponent<SoeProtectedEmployee>(building);
            SoeCompanyLookup.ClearCompanyTag(em, owned.m_Company, building);
        }

        private void TransferCompanyCash(Entity target, bool toSoe, long requested, Entity city)
        {
            EntityManager em = EntityManager;
            if (requested <= 0L || !TryResolveOwnedBuilding(em, target, out Entity building)) return;

            SoeBuildingOwned owned = em.GetComponentData<SoeBuildingOwned>(building);
            Entity boundBefore = owned.m_Company;
            Entity company = ResolveBoundCompany(em, building, ref owned);
            // 重绑必须立即落盘：后续任何提前 return 都不能丢掉新绑定，否则账本会指回已销毁的公司实体
            if (owned.m_Company != boundBefore)
            {
                em.SetComponentData(building, owned);
                SoeCompanyLookup.EnsureCompanyTag(em, owned.m_Company, building);
                SoeCompanyLookup.ClearCompanyTag(em, boundBefore, building);
            }
            if (company == Entity.Null || !em.HasBuffer<Resources>(company)) return;

            DynamicBuffer<Resources> resources = em.GetBuffer<Resources>(company);
            int before = EconomyUtils.GetResources(Resource.Money, resources);

            if (toSoe)
            {
                if (!CompanyCashMath.ComputeCompanyToSoe(requested, before, owned.m_Balance, out long plan))
                    return;

                EconomyUtils.AddResources(Resource.Money, -(int)plan, resources);
                int after = EconomyUtils.GetResources(Resource.Money, resources);
                long actual = (long)before - (long)after;
                if (actual <= 0L)
                {
                    Mod.Log?.Warn($"[SOE] company->soe transfer aborted for building {building.Index}: company cash did not move");
                    SoeLedger.Append(em, city, SoeLedgerEntry.KindTransferCancelled,
                        SoeLedgerEntry.ScopeCompany, building, 0L, owned.m_Balance);
                    return;
                }

                if (!TransferMath.TryAdd(owned.m_Balance, actual, out long nextBalance))
                {
                    EconomyUtils.AddResources(Resource.Money, (int)actual, resources);
                    Mod.Log?.Warn($"[SOE] company->soe overflow for building {building.Index}");
                    return;
                }

                owned.m_Balance = nextBalance;
                em.SetComponentData(building, owned);
                SoeLedger.Append(em, city, SoeLedgerEntry.KindCompanyToSoe,
                    SoeLedgerEntry.ScopeCompany, building, actual, owned.m_Balance);
            }
            else
            {
                if (!CompanyCashMath.ComputeSoeToCompany(requested, owned.m_Balance, before, out int plan))
                    return;

                EconomyUtils.AddResources(Resource.Money, plan, resources);
                int after = EconomyUtils.GetResources(Resource.Money, resources);
                long actual = (long)after - (long)before;
                if (actual <= 0L)
                {
                    Mod.Log?.Warn($"[SOE] soe->company transfer aborted for building {building.Index}: company cash did not move");
                    SoeLedger.Append(em, city, SoeLedgerEntry.KindTransferCancelled,
                        SoeLedgerEntry.ScopeCompany, building, 0L, owned.m_Balance);
                    return;
                }
                if (actual > owned.m_Balance) actual = owned.m_Balance;

                owned.m_Balance -= actual;
                em.SetComponentData(building, owned);
                SoeLedger.Append(em, city, SoeLedgerEntry.KindSoeToCompany,
                    SoeLedgerEntry.ScopeCompany, building, -actual, owned.m_Balance);
            }
        }

        private void TransferTreasurySoe(Entity target, bool toSoe, long requested, Entity city)
        {
            EntityManager em = EntityManager;
            if (requested <= 0L || !TryResolveOwnedBuilding(em, target, out Entity building)) return;

            SoeBuildingOwned owned = em.GetComponentData<SoeBuildingOwned>(building);
            SoeTreasury treasury = em.GetComponentData<SoeTreasury>(city);

            if (toSoe)
            {
                if (!CompanyCashMath.ComputeTreasuryToSoe(requested, treasury.m_Balance, owned.m_Balance, out long actual))
                    return;

                if (!TransferMath.TryAdd(owned.m_Balance, actual, out long nextSoeBalance))
                {
                    Mod.Log?.Warn($"[SOE] treasury->soe overflow for building {building.Index}");
                    return;
                }

                treasury.m_Balance -= actual;
                treasury.m_LifetimeSubsidy = SafeAdd(treasury.m_LifetimeSubsidy, actual);
                owned.m_Balance = nextSoeBalance;
                owned.m_LifetimeSubsidy = SafeAdd(owned.m_LifetimeSubsidy, actual);

                em.SetComponentData(city, treasury);
                em.SetComponentData(building, owned);
                SoeLedger.Append(em, city, SoeLedgerEntry.KindTreasuryToSoe,
                    SoeLedgerEntry.ScopeTreasury, building, -actual, treasury.m_Balance);
            }
            else
            {
                long reserve = DividendMath.ComputeMonthlyReserve(owned.m_LastMonthWage, owned.m_LastPeriodCost);
                if (!CompanyCashMath.ComputeSoeToTreasury(requested, owned.m_Balance, reserve, treasury.m_Balance, out long actual))
                    return;

                owned.m_Balance -= actual;
                owned.m_LifetimeRemitted = SafeAdd(owned.m_LifetimeRemitted, actual);
                treasury.m_Balance += actual;
                treasury.m_LifetimeRemitted = SafeAdd(treasury.m_LifetimeRemitted, actual);

                em.SetComponentData(building, owned);
                em.SetComponentData(city, treasury);
                SoeLedger.Append(em, city, SoeLedgerEntry.KindSoeToTreasury,
                    SoeLedgerEntry.ScopeTreasury, building, actual, treasury.m_Balance);
            }
        }

        private void SetCustomMaxWorkers(Entity target, int requested, Entity city)
        {
            EntityManager em = EntityManager;
            if (!TryResolveOwnedBuilding(em, target, out Entity building)) return;

            int clamped = requested <= 0 ? 0 : (requested > SoeEnterpriseEmployment.MaxAllowedWorkers ? SoeEnterpriseEmployment.MaxAllowedWorkers : requested);
            SoeEnterpriseEmployment cfg = em.HasComponent<SoeEnterpriseEmployment>(building)
                ? em.GetComponentData<SoeEnterpriseEmployment>(building)
                : SoeEnterpriseEmployment.CreateDefault();
            cfg.m_CustomMaxWorkers = clamped;

            if (em.HasComponent<SoeEnterpriseEmployment>(building))
                em.SetComponentData(building, cfg);
            else
                em.AddComponentData(building, cfg);

            // 立即应用到公司的 WorkProvider（暂停时也能立刻看到编制变更）
            SoeBuildingOwned owned = em.GetComponentData<SoeBuildingOwned>(building);
            Entity company = ResolveBoundCompany(em, building, ref owned);
            if (company != Entity.Null && em.HasComponent<WorkProvider>(company))
            {
                bool ironRiceBowl = !em.HasComponent<SoeCityPolicies>(city)
                    || em.GetComponentData<SoeCityPolicies>(city).Has(SoeCityPolicies.FlagIronRiceBowl);
                int protectedCount = (ironRiceBowl && em.HasBuffer<SoeProtectedEmployee>(building))
                    ? em.GetBuffer<SoeProtectedEmployee>(building, true).Length
                    : 0;
                WorkProvider wp = em.GetComponentData<WorkProvider>(company);
                int baseMax = cfg.m_VanillaMaxWorkers > 0 ? cfg.m_VanillaMaxWorkers : wp.m_MaxWorkers;
                int effective = CompanyCashMath.ComputeEffectiveMaxWorkers(clamped, baseMax, protectedCount);
                if (wp.m_MaxWorkers != effective)
                {
                    wp.m_MaxWorkers = effective;
                    em.SetComponentData(company, wp);
                }
            }
        }

        private void SetTreasuryFlag(Entity city, byte flag, bool value)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<SoeTreasury>(city)) return;
            SoeTreasury t = em.GetComponentData<SoeTreasury>(city);
            if (flag == SoeTreasury.FlagAutoRemit) t.AutoRemit = value;
            else if (flag == SoeTreasury.FlagAutoSubsidy) t.AutoSubsidy = value;
            em.SetComponentData(city, t);
        }

        private void ConfirmPendingRemit(Entity city)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<SoeTreasury>(city)) return;

            SoeTreasury t = em.GetComponentData<SoeTreasury>(city);
            if (t.m_PendingRemit <= 0L) return;

            long amount = t.m_PendingRemit;
            if (!TransferMath.TryAdd(t.m_Balance, amount, out long nb))
            {
                Mod.Log?.Warn($"[SOE] confirmPendingRemit skipped: treasury overflow (pending={amount}, balance={t.m_Balance})");
                return;
            }

            t.m_PendingRemit = 0L;
            t.m_Balance = nb;
            t.m_LifetimeRemitted = SafeAdd(t.m_LifetimeRemitted, amount);
            em.SetComponentData(city, t);
            SoeLedger.Append(em, city, SoeLedgerEntry.KindRemit,
                SoeLedgerEntry.ScopeTreasury, Entity.Null, amount, t.m_Balance);
        }

        private void SetPolicyFlag(Entity city, int flag, bool enabled)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<SoeCityPolicies>(city)) return;
            int validFlag = flag & SoeCityPolicies.AllValidFlagsMask;
            if (validFlag == 0) return;

            SoeCityPolicies p = em.GetComponentData<SoeCityPolicies>(city);
            p.Set(validFlag, enabled);
            em.SetComponentData(city, p);
        }

        private void SetMinWage(Entity city, int minWage)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<SoeCityPolicies>(city)) return;
            int clamped = minWage < 0 ? 0 : (minWage > SoeCityPolicies.MaxMinWage ? SoeCityPolicies.MaxMinWage : minWage);
            SoeCityPolicies p = em.GetComponentData<SoeCityPolicies>(city);
            p.m_MinWage = clamped;
            em.SetComponentData(city, p);
        }

        private static bool TryResolveOwnedBuilding(EntityManager em, Entity entity, out Entity building)
        {
            building = Entity.Null;
            if (entity == Entity.Null || !em.Exists(entity) || em.HasComponent<Deleted>(entity)
                || em.HasComponent<Destroyed>(entity) || em.HasComponent<Temp>(entity))
                return false;

            if (em.HasComponent<SoeBuildingOwned>(entity) && em.HasComponent<Building>(entity))
            {
                building = entity;
                return true;
            }

            if (SoeCompanyLookup.IsOperatingCompany(em, entity, out Entity prop)
                && !em.HasComponent<Temp>(prop)
                && !em.HasComponent<Destroyed>(prop)
                && em.HasComponent<SoeBuildingOwned>(prop))
            {
                building = prop;
                return true;
            }

            return false;
        }

        private static Entity ResolveBoundCompany(EntityManager em, Entity building, ref SoeBuildingOwned owned)
        {
            Entity company = owned.m_Company;
            if (SoeCompanyLookup.IsOperatingCompany(em, company, out Entity prop) && prop == building)
                return company;

            company = SoeCompanyLookup.FindCompanyOfBuilding(em, building);
            if (company != Entity.Null && SoeCompanyLookup.IsOperatingCompany(em, company, out prop) && prop == building)
            {
                owned.m_Company = company;
                return company;
            }
            return Entity.Null;
        }

        /// <summary>
        /// 记录接管前的原版编制上限。0 表示「不知道」（旧存档），调用方据此不做降级写回。
        /// </summary>
        private static ushort ReadVanillaMaxWorkers(EntityManager em, Entity company)
        {
            if (company == Entity.Null || !em.Exists(company) || !em.HasComponent<WorkProvider>(company))
                return 0;

            int max = em.GetComponentData<WorkProvider>(company).m_MaxWorkers;
            if (max < 1) max = 1;
            if (max > ushort.MaxValue) max = ushort.MaxValue;
            return (ushort)max;
        }

        private static long SafeAdd(long a, long b)
        {
            return TransferMath.TryAdd(a, b, out long r) ? r : long.MaxValue;
        }
    }
}
