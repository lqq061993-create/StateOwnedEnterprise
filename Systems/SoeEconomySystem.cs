using Colossal.Serialization.Entities;
using Game;
using Game.Buildings;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Serialization;
using Game.Simulation;
using StateOwnedEnterprise.Logic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.Scripting;

namespace StateOwnedEnterprise.Systems
{
    /// <summary>
    /// 国企结算系统：月结上缴 / 补贴 / 欠付 / 兜底降档。
    ///
    /// 数据来源（反编译核实）：只读 CompanyStatisticData 的**当期值**。
    /// 这组字段（m_Income / m_Profit / m_WagePaid / m_RentPaid / m_CostBuyResource / m_TaxPaid）
    /// 在每个统计周期开始时被清零重算，不是累加器，取差值无意义。
    ///
    /// 排序：UpdateAfter&lt;CompanyEconomyStatisticSystem&gt;，确保读到的是原版刚算完的结果。
    /// </summary>
    [Preserve]
    [UpdateAfter(typeof(CompanyEconomyStatisticSystem))]
    public partial class SoeEconomySystem : GameSystemBase
    {
        private CitySystem m_CitySystem;
        private SimulationSystem m_SimulationSystem;
        private EntityQuery m_OwnedQuery;
        private uint m_LastProcessedDay = uint.MaxValue;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_CitySystem = World.GetOrCreateSystemManaged<CitySystem>();
            m_SimulationSystem = World.GetOrCreateSystemManaged<SimulationSystem>();
            m_OwnedQuery = GetEntityQuery(ComponentType.ReadWrite<SoeBuildingOwned>());
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_LastProcessedDay = uint.MaxValue;
            SoeClock.CurrentDay = 0u;
        }

        [Preserve]
        protected override void OnUpdate()
        {
            uint frame = m_SimulationSystem.frameIndex;
            uint day = DividendMath.FrameToDay(frame, SoeClock.PeriodsPerDay, SoeClock.FramesPerPeriod);
            SoeClock.CurrentDay = day;

            Entity city = m_CitySystem.City;
            if (city == Entity.Null || !EntityManager.HasComponent<SoeTreasury>(city)) return;

            // 每个游戏日只结算一次（262,144 帧/日）
            if (day == m_LastProcessedDay) return;
            m_LastProcessedDay = day;

            EntityManager em = EntityManager;
            SoeTreasury treasury = em.GetComponentData<SoeTreasury>(city);

            int targetWagePct = Mod.Settings != null ? Mod.Settings.DefaultWageMultiplierPercent : 100;
            int targetWageRaw = targetWagePct * 100;
            if (targetWageRaw < 5000) targetWageRaw = 5000;
            if (targetWageRaw > 20000) targetWageRaw = 20000;
            ushort targetWageMultiplier = (ushort)targetWageRaw;

            using (NativeArray<Entity> buildings = m_OwnedQuery.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < buildings.Length; i++)
                {
                    Entity building = buildings[i];
                    if (!em.Exists(building) || em.HasComponent<Deleted>(building)) continue;
                    if (!em.HasComponent<Building>(building)) continue;

                    SoeBuildingOwned owned = em.GetComponentData<SoeBuildingOwned>(building);

                    // 没有有效公司就跳过本期结算（等 CleanupSystem 重新绑定）
                    Entity company = owned.m_Company;
                    if (company == Entity.Null
                        || !em.Exists(company)
                        || em.HasComponent<Deleted>(company)
                        || !em.HasComponent<CompanyStatisticData>(company))
                    {
                        continue;
                    }

                    CompanyStatisticData stat = em.GetComponentData<CompanyStatisticData>(company);

                    // 快照当期值（不是差值）
                    owned.m_LastPeriodIncome = stat.m_Income;
                    long cost = (long)stat.m_WagePaid + stat.m_RentPaid + stat.m_CostBuyResource + stat.m_TaxPaid;
                    owned.m_LastPeriodCost = cost;
                    owned.m_LastMonthProfit = stat.m_Profit;

                    if (stat.m_WagePaid > 0) owned.m_LastMonthWage = stat.m_WagePaid;

                    SettleMonth(em, city, building, targetWageMultiplier, ref owned, ref treasury, stat.m_Profit);
                    owned.m_LastSettleDay = day;
                    treasury.m_LastSettleDay = day;
                    em.SetComponentData(building, owned);
                }
            }

            em.SetComponentData(city, treasury);
        }

        /// <summary>单个企业的周期结算。</summary>
        private static void SettleMonth(
            EntityManager em,
            Entity city,
            Entity building,
            ushort targetWageMultiplier,
            ref SoeBuildingOwned owned,
            ref SoeTreasury treasury,
            long profit)
        {
            long treasuryBalance = treasury.m_Balance;
            long pendingRemit = treasury.m_PendingRemit;

            DividendMath.SettlePeriod(
                profit,
                owned.m_DividendRate,
                owned.m_LastMonthWage,
                owned.m_LastPeriodCost,
                treasury.AutoRemit,
                treasury.AutoSubsidy,
                owned.Has(SoeBuildingOwned.FlagAutoCutWage),
                owned.Has(SoeBuildingOwned.FlagAutoCutProduction),
                targetWageMultiplier,
                owned.m_LossToleranceDays,
                ref owned.m_Balance,
                ref owned.m_Arrears,
                ref owned.m_DaysInLoss,
                ref owned.m_WageMultiplier,
                ref owned.m_ProdIntensity,
                ref treasuryBalance,
                ref pendingRemit,
                out long remitted,
                out long paidSubsidy,
                out long arrearsDelta,
                out long _);

            treasury.m_Balance = treasuryBalance;
            treasury.m_PendingRemit = pendingRemit;

            if (remitted > 0L)
            {
                owned.m_LifetimeRemitted = SafeAdd(owned.m_LifetimeRemitted, remitted);
                if (treasury.AutoRemit)
                {
                    treasury.m_LifetimeRemitted = SafeAdd(treasury.m_LifetimeRemitted, remitted);
                    SoeLedger.Append(em, city, SoeLedgerEntry.KindRemit,
                        SoeLedgerEntry.ScopeTreasury, building, remitted, treasury.m_Balance);
                }
                else
                {
                    SoeLedger.Append(em, city, SoeLedgerEntry.KindRemit,
                        SoeLedgerEntry.ScopeCompany, building, remitted, owned.m_Balance);
                }
            }

            if (paidSubsidy > 0L)
            {
                treasury.m_LifetimeSubsidy = SafeAdd(treasury.m_LifetimeSubsidy, paidSubsidy);
                owned.m_LifetimeSubsidy = SafeAdd(owned.m_LifetimeSubsidy, paidSubsidy);
                SoeLedger.Append(em, city, SoeLedgerEntry.KindCoverLoss,
                    SoeLedgerEntry.ScopeTreasury, building, -paidSubsidy, treasury.m_Balance);
            }

            if (arrearsDelta > 0L)
            {
                SoeLedger.Append(em, city, SoeLedgerEntry.KindArrears,
                    SoeLedgerEntry.ScopeCompany, building, arrearsDelta, owned.m_Balance);
            }
        }

        private static long SafeAdd(long a, long b)
        {
            return TransferMath.TryAdd(a, b, out long r) ? r : long.MaxValue;
        }
    }
}
