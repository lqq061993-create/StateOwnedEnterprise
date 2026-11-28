using Colossal.Serialization.Entities;
using Game;
using Game.Buildings;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Economy;
using Game.Simulation;
using StateOwnedEnterprise.Logic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.Scripting;

namespace StateOwnedEnterprise.Systems
{
    internal struct CompanyCashTransferRequest
    {
        public Entity Target;
        public bool ToSoe;
        public long Amount;
    }

    /// <summary>
    /// 转国企 / 转回私营 / 公司现金与国企账户互转。
    ///
    /// 方向（反编译核实）：PropertyRenter 挂在**公司**身上并指向建筑，
    /// 同时兼容传入公司实体或建筑实体。
    /// </summary>
    [Preserve]
    public partial class SoeConversionSystem : GameSystemBase
    {
        private CitySystem m_CitySystem;

        private NativeQueue<Entity> m_ConvertQueue;
        private NativeQueue<Entity> m_RevertQueue;
        private NativeQueue<CompanyCashTransferRequest> m_CashTransferQueue;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_CitySystem = World.GetOrCreateSystemManaged<CitySystem>();
            m_ConvertQueue = new NativeQueue<Entity>(Allocator.Persistent);
            m_RevertQueue = new NativeQueue<Entity>(Allocator.Persistent);
            m_CashTransferQueue = new NativeQueue<CompanyCashTransferRequest>(Allocator.Persistent);
        }

        [Preserve]
        protected override void OnDestroy()
        {
            if (m_ConvertQueue.IsCreated) m_ConvertQueue.Dispose();
            if (m_RevertQueue.IsCreated) m_RevertQueue.Dispose();
            if (m_CashTransferQueue.IsCreated) m_CashTransferQueue.Dispose();
            base.OnDestroy();
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            while (m_ConvertQueue.IsCreated && m_ConvertQueue.Count > 0) m_ConvertQueue.TryDequeue(out _);
            while (m_RevertQueue.IsCreated && m_RevertQueue.Count > 0) m_RevertQueue.TryDequeue(out _);
            while (m_CashTransferQueue.IsCreated && m_CashTransferQueue.Count > 0) m_CashTransferQueue.TryDequeue(out _);
        }

        public void RequestConvert(Entity entity) => m_ConvertQueue.Enqueue(entity);
        public void RequestRevert(Entity entity) => m_RevertQueue.Enqueue(entity);

        public void RequestCompanyCashTransfer(Entity target, bool toSoe, long amount)
        {
            if (target == Entity.Null || amount <= 0L) return;
            m_CashTransferQueue.Enqueue(new CompanyCashTransferRequest
            {
                Target = target,
                ToSoe = toSoe,
                Amount = amount,
            });
        }

        [Preserve]
        protected override void OnUpdate()
        {
            FlushPending();
        }

        public void FlushPending()
        {
            Entity city = m_CitySystem.City;
            if (city == Entity.Null) return;
            SoeTreasuryInitSystem.EnsureInitialized(EntityManager, city);
            if (!EntityManager.HasComponent<SoeTreasury>(city)) return;

            while (m_ConvertQueue.IsCreated && m_ConvertQueue.Count > 0)
            {
                if (m_ConvertQueue.TryDequeue(out Entity target)) Convert(target, city);
            }
            while (m_CashTransferQueue.IsCreated && m_CashTransferQueue.Count > 0)
            {
                if (m_CashTransferQueue.TryDequeue(out CompanyCashTransferRequest req)) TransferCompanyCash(req, city);
            }
            while (m_RevertQueue.IsCreated && m_RevertQueue.Count > 0)
            {
                if (m_RevertQueue.TryDequeue(out Entity target)) Revert(target, city);
            }
        }

        private void Convert(Entity entity, Entity city)
        {
            EntityManager em = EntityManager;

            if (entity == Entity.Null || !em.Exists(entity) || em.HasComponent<Deleted>(entity)) return;

            Entity company = entity;
            if (!em.HasComponent<CompanyData>(company))
            {
                if (!em.HasComponent<Building>(entity)) return;
                company = SoeCompanyLookup.FindCompanyOfBuilding(em, entity);
                if (company == Entity.Null) return;
            }

            if (!SoeCompanyLookup.IsOperatingCompany(em, company, out Entity building)) return;
            if (em.HasComponent<SoeBuildingOwned>(building)) return; // 防重复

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

            // 初始化快照，避免首月空值
            owned.CaptureStatistics(em.GetComponentData<CompanyStatisticData>(company));

            em.AddComponentData(building, owned);
            SoeCompanyLookup.EnsureCompanyTag(em, company, building);

            SoeLedger.Append(em, city, SoeLedgerEntry.KindConvert,
                SoeLedgerEntry.ScopeCompany, building, 0L, owned.m_Balance);
        }

        private void Revert(Entity entity, Entity city)
        {
            EntityManager em = EntityManager;
            if (entity == Entity.Null || !em.Exists(entity) || em.HasComponent<Deleted>(entity)) return;

            Entity building;
            if (em.HasComponent<SoeBuildingOwned>(entity))
            {
                if (!em.HasComponent<Building>(entity)) return;
                building = entity;
            }
            else if (!SoeCompanyLookup.IsOperatingCompany(em, entity, out building)
                || !em.HasComponent<SoeBuildingOwned>(building))
            {
                return;
            }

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

            em.RemoveComponent<SoeBuildingOwned>(building);
            SoeCompanyLookup.ClearCompanyTag(em, owned.m_Company, building);
        }

        private void TransferCompanyCash(CompanyCashTransferRequest req, Entity city)
        {
            EntityManager em = EntityManager;
            if (req.Target == Entity.Null || !em.Exists(req.Target) || em.HasComponent<Deleted>(req.Target)) return;
            if (req.Amount <= 0L) return;

            Entity building;
            if (em.HasComponent<SoeBuildingOwned>(req.Target) && em.HasComponent<Building>(req.Target))
            {
                building = req.Target;
            }
            else if (!SoeCompanyLookup.IsOperatingCompany(em, req.Target, out building)
                || !em.HasComponent<SoeBuildingOwned>(building))
            {
                return;
            }

            SoeBuildingOwned owned = em.GetComponentData<SoeBuildingOwned>(building);
            Entity company = owned.m_Company;
            if (!SoeCompanyLookup.IsOperatingCompany(em, company, out Entity prop) || prop != building)
            {
                company = SoeCompanyLookup.FindCompanyOfBuilding(em, building);
                if (company == Entity.Null || !SoeCompanyLookup.IsOperatingCompany(em, company, out prop) || prop != building)
                    return;
                owned.m_Company = company;
            }

            if (!em.HasBuffer<Resources>(company)) return;

            DynamicBuffer<Resources> resources = em.GetBuffer<Resources>(company);
            int before = EconomyUtils.GetResources(Resource.Money, resources);

            if (req.ToSoe)
            {
                if (!CompanyCashMath.ComputeCompanyToSoe(req.Amount, before, owned.m_Balance, out long plan))
                    return;

                EconomyUtils.AddResources(Resource.Money, -(int)plan, resources);
                int after = EconomyUtils.GetResources(Resource.Money, resources);
                long actual = (long)before - (long)after;
                if (actual <= 0L) return;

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
                if (!CompanyCashMath.ComputeSoeToCompany(req.Amount, owned.m_Balance, before, out int plan))
                    return;

                EconomyUtils.AddResources(Resource.Money, plan, resources);
                int after = EconomyUtils.GetResources(Resource.Money, resources);
                long actual = (long)after - (long)before;
                if (actual <= 0L) return;
                if (actual > owned.m_Balance) actual = owned.m_Balance;

                owned.m_Balance -= actual;
                em.SetComponentData(building, owned);
                SoeLedger.Append(em, city, SoeLedgerEntry.KindSoeToCompany,
                    SoeLedgerEntry.ScopeCompany, building, -actual, owned.m_Balance);
            }
        }

        private static long SafeAdd(long a, long b)
        {
            return TransferMath.TryAdd(a, b, out long r) ? r : long.MaxValue;
        }
    }
}
