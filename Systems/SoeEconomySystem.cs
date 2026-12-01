using System;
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

                    int minimumWage = hasEconParams && policies.Has(SoeCityPolicies.FlagMinWageGuarantee)
                        ? policies.m_MinWage : 0;
                    if (minimumWage > 0 || em.HasBuffer<SoeWageDebt>(building))
                        PayMinimumWageTopUp(em, city, building, company, minimumWage, econParams, ref owned, ref treasury);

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
                out long _,
                wageReserve: SoeWageDebt.Outstanding(em, building));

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
            if (!em.HasBuffer<SoeWageDebt>(building)) em.AddBuffer<SoeWageDebt>(building);
            var debts = em.GetBuffer<SoeWageDebt>(building);
            long paidFromCompany = 0;
            long paidFromTreasury = 0;

            // Settle earlier payees even if they no longer work here or the policy was disabled.
            for (int i = 0; i < debts.Length;)
            {
                var debt = debts[i];
                if (debt.Amount <= 0 || debt.Household == Entity.Null || !em.Exists(debt.Household) ||
                    em.HasComponent<Deleted>(debt.Household))
                {
                    debts.RemoveAt(i);
                    continue;
                }

                debt.Amount -= CreditWages(em, debt.Household, debt.Amount, ref owned, ref treasury,
                    ref paidFromCompany, ref paidFromTreasury);
                if (debt.Amount == 0) debts.RemoveAt(i);
                else debts[i++] = debt;
            }

            if (minWage > 0 && em.HasBuffer<Employee>(company))
            {
                foreach (Employee employee in em.GetBuffer<Employee>(company, true))
                {
                    Entity worker = employee.m_Worker;
                    if (SoeEmploymentSystem.IsWorkerDeadOrGone(em, worker) || !em.HasComponent<HouseholdMember>(worker))
                        continue;
                    Entity household = em.GetComponentData<HouseholdMember>(worker).m_Household;
                    if (household == Entity.Null || !em.Exists(household) || em.HasComponent<Deleted>(household))
                        continue;
                    int vanillaWage = Math.Max(0, econParams.GetWage(Math.Min(4, (int)employee.m_Level)));
                    long due = CompanyCashMath.ComputeWageTopUp(vanillaWage, minWage);
                    if (due <= 0) continue;

                    long unpaid = due - CreditWages(em, household, due, ref owned, ref treasury,
                        ref paidFromCompany, ref paidFromTreasury);
                    if (unpaid <= 0) continue;

                    int index = 0;
                    while (index < debts.Length && debts[index].Household != household) index++;
                    if (index == debts.Length) debts.Add(new SoeWageDebt { Household = household, Amount = unpaid });
                    else debts[index] = new SoeWageDebt { Household = household, Amount = SafeAdd(debts[index].Amount, unpaid) };
                }
            }

            treasury.m_LifetimeSubsidy = SafeAdd(treasury.m_LifetimeSubsidy, paidFromTreasury);
            owned.m_LifetimeSubsidy = SafeAdd(owned.m_LifetimeSubsidy, paidFromTreasury);
            long totalPaid = SafeAdd(paidFromCompany, paidFromTreasury);
            if (totalPaid > 0)
            {
                SoeLedger.Append(em, city, SoeLedgerEntry.KindWageDelta,
                    paidFromTreasury > 0 ? SoeLedgerEntry.ScopeTreasury : SoeLedgerEntry.ScopeCompany,
                    building, -totalPaid, paidFromTreasury > 0 ? treasury.m_Balance : owned.m_Balance);
            }
        }

        private static long CreditWages(EntityManager em, Entity household, long due, ref SoeBuildingOwned owned,
            ref SoeTreasury treasury, ref long paidFromCompany, ref long paidFromTreasury)
        {
            if (!em.HasBuffer<Resources>(household)) return 0;
            long company = Math.Min(due, Math.Max(0L, owned.m_Balance));
            long city = treasury.AutoSubsidy ? Math.Min(due - company, Math.Max(0L, treasury.m_Balance)) : 0;
            var resources = em.GetBuffer<Resources>(household);
            int before = EconomyUtils.GetResources(Resource.Money, resources);
            int credit = (int)Math.Min(int.MaxValue, Math.Min((long)int.MaxValue - before, company + city));
            if (credit <= 0) return 0;

            EconomyUtils.AddResources(Resource.Money, credit, resources);
            long deposited = Math.Max(0L, (long)EconomyUtils.GetResources(Resource.Money, resources) - before);
            long companyPaid = Math.Min(company, deposited);
            long cityPaid = deposited - companyPaid;
            owned.m_Balance -= companyPaid;
            treasury.m_Balance -= cityPaid;
            paidFromCompany = SafeAdd(paidFromCompany, companyPaid);
            paidFromTreasury = SafeAdd(paidFromTreasury, cityPaid);
            return deposited;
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
