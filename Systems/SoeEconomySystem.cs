using Colossal.Serialization.Entities;
using Game;
using Game.Buildings;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Economy;
using Game.Prefabs;
using Game.Simulation;
using StateOwnedEnterprise.Logic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.Scripting;

namespace StateOwnedEnterprise.Systems
{
    /// <summary>
    /// 国企结算系统：月结上缴 / 补贴 / 欠付 / 兜底降档 / 最低薪资补差 / 国企政策执行。
    /// 排序：UpdateAfter&lt;CompanyEconomyStatisticSystem&gt;，确保读到的是原版刚算完的结果。
    /// </summary>
    [Preserve]
    [UpdateAfter(typeof(CompanyEconomyStatisticSystem))]
    public partial class SoeEconomySystem : GameSystemBase
    {
        private CitySystem m_CitySystem;
        private SimulationSystem m_SimulationSystem;
        private EntityQuery m_OwnedQuery;
        private EntityQuery m_EconomyParamQuery;
        private uint m_LastProcessedDay = uint.MaxValue;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_CitySystem = World.GetOrCreateSystemManaged<CitySystem>();
            m_SimulationSystem = World.GetOrCreateSystemManaged<SimulationSystem>();
            m_OwnedQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadWrite<SoeBuildingOwned>() },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Game.Tools.Temp>() },
            });
            m_EconomyParamQuery = GetEntityQuery(ComponentType.ReadOnly<EconomyParameterData>());
        }

        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_LastProcessedDay = uint.MaxValue;
        }

        [Preserve]
        protected override void OnUpdate()
        {
            uint day = SoeClock.DayAtFrame(m_SimulationSystem.frameIndex);

            Entity city = m_CitySystem.City;
            if (city == Entity.Null || !EntityManager.Exists(city) || !EntityManager.HasComponent<SoeTreasury>(city)) return;

            if (day == m_LastProcessedDay) return;
            m_LastProcessedDay = day;

            EntityManager em = EntityManager;
            SoeTreasury treasury = em.GetComponentData<SoeTreasury>(city);
            SoeCityPolicies policies = em.HasComponent<SoeCityPolicies>(city)
                ? em.GetComponentData<SoeCityPolicies>(city)
                : SoeCityPolicies.CreateDefault();

            bool hasEconParams = m_EconomyParamQuery.TryGetSingleton<EconomyParameterData>(out EconomyParameterData econParams);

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
                    if (!em.Exists(building) || em.HasComponent<Deleted>(building)
                        || em.HasComponent<Destroyed>(building) || em.HasComponent<Game.Tools.Temp>(building))
                        continue;
                    if (!em.HasComponent<Building>(building)) continue;

                    SoeBuildingOwned owned = em.GetComponentData<SoeBuildingOwned>(building);
                    if (owned.m_LastSettleDay == day) continue;

                    Entity company = owned.m_Company;
                    if (!SoeCompanyLookup.IsOperatingCompany(em, company, out Entity property)
                        || property != building)
                    {
                        continue;
                    }

                    CompanyStatisticData stat = em.GetComponentData<CompanyStatisticData>(company);
                    owned.CaptureStatistics(stat);

                    long effectiveProfit = stat.m_Profit;
                    if (policies.Has(SoeCityPolicies.FlagEfficiencyBoost) && effectiveProfit > 0L)
                    {
                        // 稳产增效激励政策：扣除 5% 正利润作绩效基金
                        effectiveProfit -= effectiveProfit / 20L;
                    }

                    byte effectiveDividendRate = owned.m_DividendRate;
                    if (policies.Has(SoeCityPolicies.FlagPriceControlConcession))
                    {
                        // 民生保供让利：上缴比例下调 20 个百分点
                        effectiveDividendRate = effectiveDividendRate > 20 ? (byte)(effectiveDividendRate - 20) : (byte)0;
                    }

                    bool allowAutoCutWage = owned.Has(SoeBuildingOwned.FlagAutoCutWage)
                        && !policies.Has(SoeCityPolicies.FlagIronRiceBowl);

                    SettleMonth(
                        em, city, building, targetWageMultiplier,
                        effectiveDividendRate, allowAutoCutWage,
                        ref owned, ref treasury, effectiveProfit);

                    // 最低薪资保障：向低于最低月薪标准的在职员工家庭发放真实薪资补差
                    if (hasEconParams && policies.Has(SoeCityPolicies.FlagMinWageGuarantee) && policies.m_MinWage > 0)
                    {
                        PayMinimumWageTopUp(em, city, building, company, policies.m_MinWage, econParams, ref owned, ref treasury);
                    }

                    // 国库运营纾困：若公司原版现金不足月运营成本的 50%，自动补足公司现金流
                    if (policies.Has(SoeCityPolicies.FlagCashflowBailout) && owned.m_LastPeriodCost > 0L)
                    {
                        ApplyCashflowBailout(em, city, building, company, ref owned, ref treasury);
                    }

                    owned.m_LastSettleDay = day;
                    treasury.m_LastSettleDay = day;
                    em.SetComponentData(building, owned);
                }
            }

            em.SetComponentData(city, treasury);
        }

        private static void SettleMonth(
            EntityManager em,
            Entity city,
            Entity building,
            ushort targetWageMultiplier,
            byte effectiveDividendRate,
            bool allowAutoCutWage,
            ref SoeBuildingOwned owned,
            ref SoeTreasury treasury,
            long profit)
        {
            long treasuryBalance = treasury.m_Balance;
            long pendingRemit = treasury.m_PendingRemit;

            DividendMath.SettlePeriod(
                profit,
                effectiveDividendRate,
                owned.m_LastMonthWage,
                owned.m_LastPeriodCost,
                treasury.AutoRemit,
                treasury.AutoSubsidy,
                allowAutoCutWage,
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

        private static void PayMinimumWageTopUp(
            EntityManager em,
            Entity city,
            Entity building,
            Entity company,
            int minWage,
            EconomyParameterData econParams,
            ref SoeBuildingOwned owned,
            ref SoeTreasury treasury)
        {
            if (!em.HasBuffer<Employee>(company)) return;

            DynamicBuffer<Employee> employees = em.GetBuffer<Employee>(company, true);
            long totalPaidFromSoe = 0L;
            long totalPaidFromTreasury = 0L;
            long totalShortfall = 0L;

            for (int i = 0; i < employees.Length; i++)
            {
                Entity worker = employees[i].m_Worker;
                if (SoeEmploymentSystem.IsWorkerDeadOrGone(em, worker)) continue;
                if (!em.HasComponent<HouseholdMember>(worker)) continue;

                Entity household = em.GetComponentData<HouseholdMember>(worker).m_Household;
                if (household == Entity.Null || !em.Exists(household) || em.HasComponent<Deleted>(household)) continue;
                if (!em.HasBuffer<Resources>(household)) continue;

                int jobLevel = employees[i].m_Level;
                if (jobLevel > 4) jobLevel = 4;
                int vanillaWage = econParams.GetWage(jobLevel);
                if (vanillaWage < 0) vanillaWage = 0;
                long topUp = CompanyCashMath.ComputeWageTopUp(vanillaWage, minWage);
                if (topUp <= 0L) continue;

                // 优先从国企账户支付，不足由国库在开启自动补亏时垫付
                long fromSoe = owned.m_Balance > 0L ? (topUp < owned.m_Balance ? topUp : owned.m_Balance) : 0L;
                long remain = topUp - fromSoe;
                long fromTreasury = 0L;
                if (remain > 0L && treasury.AutoSubsidy && treasury.m_Balance > 0L)
                {
                    fromTreasury = remain < treasury.m_Balance ? remain : treasury.m_Balance;
                    remain -= fromTreasury;
                }

                long actualPaid = fromSoe + fromTreasury;
                if (actualPaid > 0L)
                {
                    DynamicBuffer<Resources> hhRes = em.GetBuffer<Resources>(household);
                    int before = EconomyUtils.GetResources(Resource.Money, hhRes);
                    long headroom = (long)int.MaxValue - (long)before;
                    if (headroom > 0L)
                    {
                        int credit = actualPaid > headroom ? (int)headroom : (int)actualPaid;
                        EconomyUtils.AddResources(Resource.Money, credit, hhRes);
                        int after = EconomyUtils.GetResources(Resource.Money, hhRes);
                        long credited = (long)after - (long)before;
                        if (credited > 0L)
                        {
                            long deductSoe = credited < fromSoe ? credited : fromSoe;
                            long deductTreasury = credited - deductSoe;
                            owned.m_Balance -= deductSoe;
                            treasury.m_Balance -= deductTreasury;
                            totalPaidFromSoe += deductSoe;
                            totalPaidFromTreasury += deductTreasury;
                        }
                    }
                }

                if (remain > 0L)
                {
                    totalShortfall = SafeAdd(totalShortfall, remain);
                }
            }

            if (totalPaidFromTreasury > 0L)
            {
                treasury.m_LifetimeSubsidy = SafeAdd(treasury.m_LifetimeSubsidy, totalPaidFromTreasury);
                owned.m_LifetimeSubsidy = SafeAdd(owned.m_LifetimeSubsidy, totalPaidFromTreasury);
            }

            long totalPaid = totalPaidFromSoe + totalPaidFromTreasury;
            if (totalPaid > 0L)
            {
                SoeLedger.Append(em, city, SoeLedgerEntry.KindWageDelta,
                    totalPaidFromTreasury > 0L ? SoeLedgerEntry.ScopeTreasury : SoeLedgerEntry.ScopeCompany,
                    building, -totalPaid,
                    totalPaidFromTreasury > 0L ? treasury.m_Balance : owned.m_Balance);
            }

            if (totalShortfall > 0L)
            {
                owned.m_Arrears = SafeAdd(owned.m_Arrears, totalShortfall);
            }
        }

        private static void ApplyCashflowBailout(
            EntityManager em,
            Entity city,
            Entity building,
            Entity company,
            ref SoeBuildingOwned owned,
            ref SoeTreasury treasury)
        {
            if (!em.HasBuffer<Resources>(company)) return;
            DynamicBuffer<Resources> res = em.GetBuffer<Resources>(company);
            int currentCash = EconomyUtils.GetResources(Resource.Money, res);
            long targetCash = owned.m_LastPeriodCost / 2L;
            if (targetCash > int.MaxValue) targetCash = int.MaxValue;
            if (currentCash >= targetCash) return;

            long gap = targetCash - currentCash;
            long injected = 0L;

            // 先从国企账户划转
            if (CompanyCashMath.ComputeSoeToCompany(gap, owned.m_Balance, currentCash, out int fromSoe))
            {
                EconomyUtils.AddResources(Resource.Money, fromSoe, res);
                int after = EconomyUtils.GetResources(Resource.Money, res);
                long actual = (long)after - (long)currentCash;
                if (actual > 0L)
                {
                    if (actual > owned.m_Balance) actual = owned.m_Balance;
                    owned.m_Balance -= actual;
                    currentCash = after;
                    gap -= actual;
                    injected += actual;
                    SoeLedger.Append(em, city, SoeLedgerEntry.KindSoeToCompany,
                        SoeLedgerEntry.ScopeCompany, building, -actual, owned.m_Balance);
                }
            }

            // 若仍缺口且开启自动补亏，从国库直补公司运营现金
            if (gap > 0L && treasury.AutoSubsidy && CompanyCashMath.ComputeSoeToCompany(gap, treasury.m_Balance, currentCash, out int fromTreasury))
            {
                EconomyUtils.AddResources(Resource.Money, fromTreasury, res);
                int after = EconomyUtils.GetResources(Resource.Money, res);
                long actual = (long)after - (long)currentCash;
                if (actual > 0L)
                {
                    if (actual > treasury.m_Balance) actual = treasury.m_Balance;
                    treasury.m_Balance -= actual;
                    treasury.m_LifetimeSubsidy = SafeAdd(treasury.m_LifetimeSubsidy, actual);
                    owned.m_LifetimeSubsidy = SafeAdd(owned.m_LifetimeSubsidy, actual);
                    injected += actual;
                    SoeLedger.Append(em, city, SoeLedgerEntry.KindSubsidy,
                        SoeLedgerEntry.ScopeTreasury, building, -actual, treasury.m_Balance);
                }
            }
        }

        private static long SafeAdd(long a, long b)
        {
            return TransferMath.TryAdd(a, b, out long r) ? r : long.MaxValue;
        }
    }
}
