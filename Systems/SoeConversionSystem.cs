using Colossal.Serialization.Entities;
using Game;
using Game.Buildings;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Simulation;
using StateOwnedEnterprise.Logic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.Scripting;

namespace StateOwnedEnterprise.Systems
{
    /// <summary>
    /// 转国企 / 转回私营。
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

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_CitySystem = World.GetOrCreateSystemManaged<CitySystem>();
            m_ConvertQueue = new NativeQueue<Entity>(Allocator.Persistent);
            m_RevertQueue = new NativeQueue<Entity>(Allocator.Persistent);
        }

        [Preserve]
        protected override void OnDestroy()
        {
            if (m_ConvertQueue.IsCreated) m_ConvertQueue.Dispose();
            if (m_RevertQueue.IsCreated) m_RevertQueue.Dispose();
            base.OnDestroy();
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            while (m_ConvertQueue.IsCreated && m_ConvertQueue.Count > 0) m_ConvertQueue.TryDequeue(out _);
            while (m_RevertQueue.IsCreated && m_RevertQueue.Count > 0) m_RevertQueue.TryDequeue(out _);
        }

        public void RequestConvert(Entity entity) => m_ConvertQueue.Enqueue(entity);
        public void RequestRevert(Entity entity) => m_RevertQueue.Enqueue(entity);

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

            // 前置校验
            if (!em.Exists(company) || em.HasComponent<Deleted>(company)) return;
            if (!em.HasComponent<CompanyData>(company)) return;
            if (!em.HasComponent<CompanyStatisticData>(company)) return;
            if (!em.HasComponent<PropertyRenter>(company)) return;
            if (em.HasComponent<SoeCompanyTag>(company)) return; // 已转换

            if (!SoeCompanyLookup.IsOperatingCompany(em, company, out Entity building)) return;
            if (building == Entity.Null || !em.Exists(building) || em.HasComponent<Deleted>(building)) return;
            if (em.HasComponent<SoeBuildingOwned>(building)) return; // 防重复

            SoeBuildingOwned owned = SoeBuildingOwned.CreateDefault(company, SoeClock.CurrentDay);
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
            CompanyStatisticData stat = em.GetComponentData<CompanyStatisticData>(company);
            owned.m_LastPeriodIncome = stat.m_Income;
            owned.m_LastPeriodCost = (long)stat.m_WagePaid + stat.m_RentPaid
                                     + stat.m_CostBuyResource + stat.m_TaxPaid;
            owned.m_LastMonthWage = stat.m_WagePaid;
            owned.m_LastMonthProfit = stat.m_Profit;

            em.AddComponentData(building, owned);
            em.AddComponentData(company, SoeCompanyTag.CreateDefault(building));

            SoeLedger.Append(em, city, SoeLedgerEntry.KindConvert,
                SoeLedgerEntry.ScopeCompany, building, 0L, owned.m_Balance);
        }

        private void Revert(Entity entity, Entity city)
        {
            EntityManager em = EntityManager;

            if (entity == Entity.Null || !em.Exists(entity)) return;

            Entity company = Entity.Null;
            Entity building = Entity.Null;

            if (em.HasComponent<SoeBuildingOwned>(entity))
            {
                building = entity;
                company = em.GetComponentData<SoeBuildingOwned>(building).m_Company;
            }
            else if (em.HasComponent<SoeCompanyTag>(entity))
            {
                company = entity;
                building = em.GetComponentData<SoeCompanyTag>(company).m_Building;
            }
            else if (em.HasComponent<Building>(entity))
            {
                Entity renterCompany = SoeCompanyLookup.FindCompanyOfBuilding(em, entity);
                if (renterCompany != Entity.Null && em.HasComponent<SoeCompanyTag>(renterCompany))
                {
                    company = renterCompany;
                    building = em.GetComponentData<SoeCompanyTag>(company).m_Building;
                }
            }

            if (building == Entity.Null && company == Entity.Null) return;

            SoeTreasury treasury = em.GetComponentData<SoeTreasury>(city);

            if (building != Entity.Null && em.Exists(building) && em.HasComponent<SoeBuildingOwned>(building))
            {
                SoeBuildingOwned owned = em.GetComponentData<SoeBuildingOwned>(building);
                if (company == Entity.Null) company = owned.m_Company;

                long returned = 0L;
                if (owned.m_Balance > 0L)
                {
                    if (TransferMath.TryAdd(treasury.m_Balance, owned.m_Balance, out long nb))
                    {
                        treasury.m_Balance = nb;
                        treasury.m_LifetimeRemitted = SafeAdd(treasury.m_LifetimeRemitted, owned.m_Balance);
                        em.SetComponentData(city, treasury);
                        returned = owned.m_Balance;
                    }
                    else
                    {
                        Mod.Log?.Warn($"[SOE] revert skipped treasury merge for building {building.Index}: treasury overflow (balance={owned.m_Balance})");
                    }
                }

                SoeLedger.Append(em, city, SoeLedgerEntry.KindRevert,
                    SoeLedgerEntry.ScopeTreasury, building, returned, treasury.m_Balance);

                em.RemoveComponent<SoeBuildingOwned>(building);
            }
            else
            {
                SoeLedger.Append(em, city, SoeLedgerEntry.KindRevert,
                    SoeLedgerEntry.ScopeTreasury, building, 0L, treasury.m_Balance);
            }

            if (company != Entity.Null && em.Exists(company) && em.HasComponent<SoeCompanyTag>(company))
            {
                em.RemoveComponent<SoeCompanyTag>(company);
            }
        }

        private static long SafeAdd(long a, long b)
        {
            return TransferMath.TryAdd(a, b, out long r) ? r : long.MaxValue;
        }
    }
}
