using System;
using StateOwnedEnterprise.Logic;

namespace StateOwnedEnterprise.Tests
{
    /// <summary>
    /// 纯逻辑单测：不依赖游戏运行时，可直接用 csc 编译成 exe 运行。
    /// 覆盖分批金额、欠付、保留金、比例换算、溢出保护、兜底档位。
    /// </summary>
    internal static class Program
    {
        private static int s_Passed;
        private static int s_Failed;

        private static void Check(bool condition, string name)
        {
            if (condition) { s_Passed++; }
            else { s_Failed++; Console.WriteLine("  FAIL: " + name); }
        }

        private static void CheckEq(long actual, long expected, string name)
        {
            if (actual == expected) { s_Passed++; }
            else { s_Failed++; Console.WriteLine($"  FAIL: {name} (expected {expected}, actual {actual})"); }
        }

        private static int Main()
        {
            Console.WriteLine("=== TransferMath ===");
            TestTransferMath();
            Console.WriteLine("=== DividendMath ===");
            TestDividendMath();
            Console.WriteLine("=== CompanyCashMath ===");
            TestCompanyCashMath();
            Console.WriteLine("=== FormatMoney ===");
            TestFormatMoney();

            Console.WriteLine();
            Console.WriteLine($"Passed: {s_Passed}   Failed: {s_Failed}");
            return s_Failed == 0 ? 0 : 1;
        }

        private static void TestTransferMath()
        {
            // 分批：50 亿应拆成 3 片（19亿 + 19亿 + 12亿）
            CheckEq(TransferMath.CountSteps(5_000_000_000L), 3, "5B -> 3 steps");
            CheckEq(TransferMath.CountSteps(1_900_000_000L), 1, "1.9B -> 1 step");
            CheckEq(TransferMath.CountSteps(1_900_000_001L), 2, "1.9B+1 -> 2 steps");
            CheckEq(TransferMath.CountSteps(0L), 0, "0 -> 0 steps");
            CheckEq(TransferMath.CountSteps(-5L), 0, "negative -> 0 steps");
            CheckEq(TransferMath.CountSteps(long.MaxValue), int.MaxValue, "Int64 max step count saturates");

            CheckEq(TransferMath.StepAmount(5_000_000_000L, 0), 1_900_000_000L, "step0");
            CheckEq(TransferMath.StepAmount(5_000_000_000L, 1), 1_900_000_000L, "step1");
            CheckEq(TransferMath.StepAmount(5_000_000_000L, 2), 1_200_000_000L, "step2");
            CheckEq(TransferMath.StepAmount(5_000_000_000L, 3), 0L, "step3 exhausted");

            // 钳制
            CheckEq(TransferMath.ClampDeposit(1000L, 500L), 500L, "deposit clamped by city money");
            CheckEq(TransferMath.ClampDeposit(-1L, 500L), 0L, "deposit negative");
            CheckEq(TransferMath.ClampWithdraw(1000L, 500L), 500L, "withdraw clamped by treasury");
            CheckEq(TransferMath.ClampWithdraw(100L, 500L), 100L, "withdraw within balance");

            // 溢出
            Check(TransferMath.WouldOverflow(long.MaxValue, 1L), "overflow detect");
            Check(!TransferMath.WouldOverflow(long.MaxValue - 10L, 10L), "no overflow at boundary");
            Check(TransferMath.TryAdd(long.MaxValue, 1L, out long r1) == false, "TryAdd refuses overflow");
            CheckEq(r1, long.MaxValue, "TryAdd leaves original on overflow");
            Check(TransferMath.TryAdd(100L, 200L, out long r2), "TryAdd ok");
            CheckEq(r2, 300L, "TryAdd result");

            Check(TransferMath.TryParseAmount("9223372036854775807", out long fullAmount), "accept Int64 max as text");
            CheckEq(fullAmount, long.MaxValue, "Int64 max survives parsing");
            Check(!TransferMath.TryParseAmount("9223372036854775808", out _), "reject Int64 overflow");
            Check(!TransferMath.TryParseAmount("0", out _), "reject zero transfer");
            Check(!TransferMath.TryParseAmount("-50", out _), "reject negative transfer");
            Check(!TransferMath.TryParseAmount("1.5", out _), "reject fractional transfer");
            Check(!TransferMath.TryParseAmount("1e2", out _), "reject exponential notation");
        }

        private static void TestDividendMath()
        {
            // 上缴比例
            CheckEq(DividendMath.ComputeRemit(1000L, 60), 600L, "60% of 1000");
            CheckEq(DividendMath.ComputeRemit(0L, 60), 0L, "profit 0");
            CheckEq(DividendMath.ComputeRemit(-100L, 60), 0L, "loss -> no remit");
            CheckEq(DividendMath.ComputeRemit(1000L, 0), 0L, "0% rate");
            CheckEq(DividendMath.ComputeRemit(1000L, 100), 1000L, "100% rate");
            CheckEq(DividendMath.ComputeRemit(1000L, 200), 1000L, "rate clamps to 100");

            // 运营准备金 = 上个经济月的工资与当期运营成本取较大值。
            // 注意 CS2 一昼夜即一经济月，所以这里的 cost 本身就是一个月的成本，不能再乘周期数。
            CheckEq(DividendMath.ComputeMonthlyReserve(50_000L, 30_000L), 50_000L, "reserve picks wage when higher");
            CheckEq(DividendMath.ComputeMonthlyReserve(30_000L, 80_000L), 80_000L, "reserve picks cost when higher");
            CheckEq(DividendMath.ComputeMonthlyReserve(-100L, -200L), 0L, "reserve clamps negatives to 0");
            CheckEq(DividendMath.ComputeMonthlyReserve(-100L, 500L), 500L, "reserve handles negative wage");

            // 可提取
            CheckEq(DividendMath.ComputeMaxWithdraw(500_000L, 385_000L), 115_000L, "max withdraw");
            CheckEq(DividendMath.ComputeMaxWithdraw(300_000L, 385_000L), 0L, "below reserve -> 0");
            CheckEq(DividendMath.ComputeMaxWithdraw(-5L, 0L), 0L, "negative balance");

            // 补贴需求
            CheckEq(DividendMath.ComputeSubsidyNeed(-500L, 100L), 600L, "need = loss + arrears");
            CheckEq(DividendMath.ComputeSubsidyNeed(500L, 100L), 100L, "profit but arrears remain");
            CheckEq(DividendMath.ComputeSubsidyNeed(0L, 0L), 0L, "nothing needed");

            // 补贴分摊
            DividendMath.SplitSubsidy(1000L, 400L, out long paid, out long carried);
            CheckEq(paid, 400L, "paid = available");
            CheckEq(carried, 600L, "carried = shortfall");

            DividendMath.SplitSubsidy(1000L, 5000L, out paid, out carried);
            CheckEq(paid, 1000L, "fully paid");
            CheckEq(carried, 0L, "no arrears when covered");

            // 兜底档位
            Check(DividendMath.EvaluateLossTier(0, 30) == LossTier.None, "tier none");
            Check(DividendMath.EvaluateLossTier(3, 30) == LossTier.CutWage, "tier cut wage");
            Check(DividendMath.EvaluateLossTier(10, 30) == LossTier.CutProduction, "tier cut production");
            Check(DividendMath.EvaluateLossTier(40, 30) == LossTier.Alert, "tier alert");

            // 工资/产量降档
            CheckEq(DividendMath.StepWageDown(10000, true), 9500, "wage -500");
            CheckEq(DividendMath.StepWageDown(5000, true), 5000, "wage floor");
            CheckEq(DividendMath.StepWageDown(10000, false), 10000, "wage frozen when auto off");
            CheckEq(DividendMath.StepWageUp(9800, 10000), 10000, "wage up clamps to target");
            CheckEq(DividendMath.StepProductionDown(100, true), 90, "prod -10");
            CheckEq(DividendMath.StepProductionDown(50, true), 50, "prod floor");
            CheckEq(DividendMath.StepProductionUp(90, 100), 100, "prod up clamps");

            // 运营准备金（1 个月口径）已在上面断言，这里不再重复

            TestSettlePeriod();
            TestWageDebtReserve();
            TestRepaymentPreservesReserve();
        }

        private static void TestRepaymentPreservesReserve()
        {
            long balance = 80_000L;
            long arrears = 40_000L;
            ushort daysInLoss = 1;
            ushort wageMultiplier = 10000;
            byte production = 100;
            long treasury = 0L;
            long pendingRemit = 0L;

            DividendMath.SettlePeriod(
                profit: 10_000L, dividendRate: 60,
                lastMonthWage: 60_000L, lastPeriodCost: 80_000L,
                autoRemit: true, autoSubsidy: true,
                allowAutoCutWage: true, allowAutoCutProd: true,
                targetWageMultiplier: 10000, lossToleranceDays: 30,
                ref balance, ref arrears, ref daysInLoss, ref wageMultiplier, ref production,
                ref treasury, ref pendingRemit,
                out long remitted, out _, out long arrearsDelta, out _);

            CheckEq(balance, 80_000L, "arrears repayment preserves the operating reserve");
            CheckEq(arrears, 30_000L, "profit repays the affordable portion of arrears");
            CheckEq(arrearsDelta, -10_000L, "arrears delta records only the affordable repayment");
            CheckEq(remitted, 0L, "no remittance while arrears use the surplus");
        }

        private static void TestWageDebtReserve()
        {
            long balance = 0, arrears = 0, treasury = 0, pending = 0;
            ushort daysInLoss = 0, wage = 10000;
            byte production = 100;
            DividendMath.SettlePeriod(500L, 100, 0L, 0L, true, false, false, false,
                10000, 30, ref balance, ref arrears, ref daysInLoss, ref wage, ref production,
                ref treasury, ref pending, out long remitted, out _, out _, out _, wageReserve: 100L);

            CheckEq(balance, 100L, "profit reserves overdue wages for household payment");
            CheckEq(remitted, 400L, "only profit above the wage debt is available for remittance");
        }

        private static void TestSettlePeriod()
        {
            // 1. 盈利 + 自动上缴：准备金受保护，超出部分按比例上缴，不记欠付，并恢复工资/产量
            long bal = 100_000L;
            long arr = 0L;
            ushort lossDays = 5;
            ushort wageMul = 9000;
            byte prod = 80;
            long treasury = 50_000L;
            long pending = 0L;
            DividendMath.SettlePeriod(
                profit: 20_000L, dividendRate: 60,
                lastMonthWage: 40_000L, lastPeriodCost: 80_000L,
                autoRemit: true, autoSubsidy: true,
                allowAutoCutWage: true, allowAutoCutProd: true,
                targetWageMultiplier: 10000, lossToleranceDays: 30,
                ref bal, ref arr, ref lossDays, ref wageMul, ref prod,
                ref treasury, ref pending,
                out long remitted, out long paidSub, out long arrDelta, out long absorbed);
            // bal = 100k + 20k = 120k; reserve = 80k; avail = 40k; due = 12k -> remit = 12k
            CheckEq(remitted, 12_000L, "profit autoRemit: remitted");
            CheckEq(bal, 108_000L, "profit autoRemit: balance");
            CheckEq(treasury, 62_000L, "profit autoRemit: treasury");
            CheckEq(pending, 0L, "profit autoRemit: pending unchanged");
            CheckEq(arr, 0L, "profit autoRemit: no arrears");
            CheckEq(lossDays, 0, "profit resets lossDays");
            CheckEq(wageMul, 9500, "profit steps wage up");
            CheckEq(prod, 90, "profit steps prod up");
            CheckEq(paidSub, 0L, "profit: no subsidy");
            CheckEq(arrDelta, 0L, "profit: arrearsDelta 0");
            CheckEq(absorbed, 0L, "profit: absorbed 0");

            // 2. 盈利 + 准备金保护截留：差额不记欠付；autoRemit=false 进 pendingRemit
            bal = 70_000L; arr = 0L; lossDays = 0; wageMul = 10000; prod = 100;
            treasury = 50_000L; pending = 1_000L;
            DividendMath.SettlePeriod(
                profit: 20_000L, dividendRate: 60,
                lastMonthWage: 50_000L, lastPeriodCost: 85_000L,
                autoRemit: false, autoSubsidy: true,
                allowAutoCutWage: true, allowAutoCutProd: true,
                targetWageMultiplier: 10000, lossToleranceDays: 30,
                ref bal, ref arr, ref lossDays, ref wageMul, ref prod,
                ref treasury, ref pending,
                out remitted, out paidSub, out arrDelta, out absorbed);
            // bal = 70k + 20k = 90k; reserve = 85k; avail = 5k; due = 12k -> actualRemit = 5k
            CheckEq(remitted, 5_000L, "reserve clamp: actualRemit = avail");
            CheckEq(bal, 85_000L, "reserve clamp: reserve preserved");
            CheckEq(pending, 6_000L, "manual remit: goes to pendingRemit");
            CheckEq(treasury, 50_000L, "manual remit: treasury unchanged");
            CheckEq(arr, 0L, "reserve clamp: shortfall NOT recorded as arrears");

            // 3. 盈利优先偿还历史欠付
            bal = 10_000L; arr = 15_000L; lossDays = 2; wageMul = 10000; prod = 100;
            treasury = 50_000L; pending = 0L;
            DividendMath.SettlePeriod(
                profit: 20_000L, dividendRate: 60,
                lastMonthWage: 10_000L, lastPeriodCost: 10_000L,
                autoRemit: true, autoSubsidy: true,
                allowAutoCutWage: true, allowAutoCutProd: true,
                targetWageMultiplier: 10000, lossToleranceDays: 30,
                ref bal, ref arr, ref lossDays, ref wageMul, ref prod,
                ref treasury, ref pending,
                out remitted, out paidSub, out arrDelta, out absorbed);
            // bal = 10k + 20k = 30k; repay 15k -> bal = 15k, arr = 0; reserve = 10k, avail = 5k, due = 12k -> remit = 5k
            CheckEq(arr, 0L, "repay historical arrears");
            CheckEq(arrDelta, -15_000L, "arrearsDelta negative on repayment");
            CheckEq(remitted, 5_000L, "remit after repay and reserve");
            CheckEq(bal, 10_000L, "balance left at reserve");

            // 4. 自动上缴国库溢出保护：退回企业余额，不丢钱
            bal = 100_000L; arr = 0L; lossDays = 0; wageMul = 10000; prod = 100;
            treasury = long.MaxValue - 10L; pending = 0L;
            DividendMath.SettlePeriod(
                profit: 1_000L, dividendRate: 60,
                lastMonthWage: 0L, lastPeriodCost: 0L,
                autoRemit: true, autoSubsidy: true,
                allowAutoCutWage: true, allowAutoCutProd: true,
                targetWageMultiplier: 10000, lossToleranceDays: 30,
                ref bal, ref arr, ref lossDays, ref wageMul, ref prod,
                ref treasury, ref pending,
                out remitted, out paidSub, out arrDelta, out absorbed);
            CheckEq(remitted, 0L, "overflow autoRemit: remitted = 0");
            CheckEq(bal, 101_000L, "overflow autoRemit: money stays in balance");
            CheckEq(treasury, long.MaxValue - 10L, "overflow autoRemit: treasury untouched");

            // 5. 持平：清零亏损计数，不操作资金
            bal = 50_000L; arr = 500L; lossDays = 4; treasury = 20_000L; pending = 0L;
            DividendMath.SettlePeriod(
                profit: 0L, dividendRate: 60,
                lastMonthWage: 10_000L, lastPeriodCost: 10_000L,
                autoRemit: true, autoSubsidy: true,
                allowAutoCutWage: true, allowAutoCutProd: true,
                targetWageMultiplier: 10000, lossToleranceDays: 30,
                ref bal, ref arr, ref lossDays, ref wageMul, ref prod,
                ref treasury, ref pending,
                out remitted, out paidSub, out arrDelta, out absorbed);
            CheckEq(lossDays, 0, "breakeven resets lossDays");
            CheckEq(bal, 50_000L, "breakeven: balance unchanged");
            CheckEq(treasury, 20_000L, "breakeven: treasury unchanged");

            // 6. 亏损：先用超出准备金的可动用余额吸收，剩余净亏损由国库自动补亏（不虚增余额）
            bal = 100_000L; arr = 1_000L; lossDays = 7; wageMul = 10000; prod = 100;
            treasury = 50_000L; pending = 0L;
            DividendMath.SettlePeriod(
                profit: -30_000L, dividendRate: 60,
                lastMonthWage: 80_000L, lastPeriodCost: 70_000L,
                autoRemit: true, autoSubsidy: true,
                allowAutoCutWage: true, allowAutoCutProd: true,
                targetWageMultiplier: 10000, lossToleranceDays: 30,
                ref bal, ref arr, ref lossDays, ref wageMul, ref prod,
                ref treasury, ref pending,
                out remitted, out paidSub, out arrDelta, out absorbed);
            // reserve = 80k, avail = 20k -> absorbed = 20k, bal = 80k; netLoss = 10k; need = 10k + 1k = 11k
            CheckEq(lossDays, 8, "loss increments lossDays");
            CheckEq(absorbed, 20_000L, "loss absorbed by balance above reserve");
            CheckEq(bal, 80_000L, "loss does not breach reserve and subsidy does not inflate balance");
            CheckEq(paidSub, 11_000L, "treasury covers netLoss + arrears");
            CheckEq(treasury, 39_000L, "treasury deducted");
            CheckEq(arr, 0L, "arrears cleared by subsidy");
            CheckEq(arrDelta, -1_000L, "arrearsDelta reflects cleared arrears");
            CheckEq(wageMul, 9500, "loss day 8 cuts wage");
            CheckEq(prod, 90, "loss day 8 cuts production");

            // 7. 亏损 + 国库不足 / 关闭自动补亏
            bal = 50_000L; arr = 0L; lossDays = 0; wageMul = 10000; prod = 100;
            treasury = 3_000L; pending = 0L;
            DividendMath.SettlePeriod(
                profit: -10_000L, dividendRate: 60,
                lastMonthWage: 50_000L, lastPeriodCost: 50_000L,
                autoRemit: true, autoSubsidy: true,
                allowAutoCutWage: true, allowAutoCutProd: true,
                targetWageMultiplier: 10000, lossToleranceDays: 30,
                ref bal, ref arr, ref lossDays, ref wageMul, ref prod,
                ref treasury, ref pending,
                out remitted, out paidSub, out arrDelta, out absorbed);
            CheckEq(absorbed, 0L, "loss at reserve: absorbed 0");
            CheckEq(paidSub, 3_000L, "partial subsidy from treasury");
            CheckEq(treasury, 0L, "treasury drained to 0");
            CheckEq(arr, 7_000L, "shortfall carried to arrears");
            CheckEq(arrDelta, 7_000L, "arrearsDelta positive");
            CheckEq(wageMul, 9500, "loss day 1 cuts wage");
            CheckEq(prod, 100, "loss day 1 does not cut prod");

            // 关闭自动补亏 + long.MinValue 边界
            bal = 0L; arr = 0L; lossDays = 0; treasury = 100_000L;
            DividendMath.SettlePeriod(
                profit: long.MinValue, dividendRate: 60,
                lastMonthWage: 0L, lastPeriodCost: 0L,
                autoRemit: false, autoSubsidy: false,
                allowAutoCutWage: false, allowAutoCutProd: false,
                targetWageMultiplier: 10000, lossToleranceDays: 30,
                ref bal, ref arr, ref lossDays, ref wageMul, ref prod,
                ref treasury, ref pending,
                out remitted, out paidSub, out arrDelta, out absorbed);
            CheckEq(paidSub, 0L, "autoSubsidy off: paid 0");
            CheckEq(arr, long.MaxValue, "long.MinValue loss clamped to MaxValue");
            CheckEq(treasury, 100_000L, "autoSubsidy off: treasury untouched");

            // 8. 手动上缴时 pendingRemit 溢出保护：退回企业余额，不丢钱
            bal = 100_000L; arr = 0L; lossDays = 0; wageMul = 10000; prod = 100;
            treasury = 0L; pending = long.MaxValue - 10L;
            DividendMath.SettlePeriod(
                profit: 1_000L, dividendRate: 60,
                lastMonthWage: 0L, lastPeriodCost: 0L,
                autoRemit: false, autoSubsidy: true,
                allowAutoCutWage: true, allowAutoCutProd: true,
                targetWageMultiplier: 10000, lossToleranceDays: 30,
                ref bal, ref arr, ref lossDays, ref wageMul, ref prod,
                ref treasury, ref pending,
                out remitted, out paidSub, out arrDelta, out absorbed);
            CheckEq(remitted, 0L, "overflow pendingRemit: remitted = 0");
            CheckEq(bal, 101_000L, "overflow pendingRemit: money stays in balance");
            CheckEq(pending, long.MaxValue - 10L, "overflow pendingRemit: pending untouched");

            // 9. daysInLoss == ushort.MaxValue 饱和与 Alert 档位降档
            bal = 0L; arr = 0L; lossDays = ushort.MaxValue; wageMul = 6000; prod = 70;
            treasury = 0L; pending = 0L;
            DividendMath.SettlePeriod(
                profit: -1_000L, dividendRate: 60,
                lastMonthWage: 0L, lastPeriodCost: 0L,
                autoRemit: false, autoSubsidy: false,
                allowAutoCutWage: true, allowAutoCutProd: true,
                targetWageMultiplier: 10000, lossToleranceDays: 30,
                ref bal, ref arr, ref lossDays, ref wageMul, ref prod,
                ref treasury, ref pending,
                out remitted, out paidSub, out arrDelta, out absorbed);
            CheckEq(lossDays, ushort.MaxValue, "daysInLoss saturates at ushort.MaxValue");
            CheckEq(wageMul, 5500, "Alert tier still steps wage down");
            CheckEq(prod, 60, "Alert tier still steps production down");
        }

        private static void TestCompanyCashMath()
        {
            Check(CompanyCashMath.ComputeCompanyToSoe(50_000L, 120_000, 10_000L, out long a1), "company->soe ok");
            CheckEq(a1, 50_000L, "company->soe exact amount");

            Check(CompanyCashMath.ComputeCompanyToSoe(500_000L, 120_000, 10_000L, out long a2), "company->soe clamps to cash");
            CheckEq(a2, 120_000L, "company->soe clamped amount");

            Check(!CompanyCashMath.ComputeCompanyToSoe(10_000L, 0, 10_000L, out _), "company->soe zero cash rejected");
            Check(!CompanyCashMath.ComputeCompanyToSoe(10_000L, -500, 10_000L, out _), "company->soe negative cash rejected");
            Check(!CompanyCashMath.ComputeCompanyToSoe(0L, 10_000, 10_000L, out _), "company->soe zero request rejected");

            Check(CompanyCashMath.ComputeCompanyToSoe(1_000L, 1_000, long.MaxValue - 300L, out long a3), "company->soe clamps to Int64 room");
            CheckEq(a3, 300L, "company->soe Int64 room amount");
            Check(!CompanyCashMath.ComputeCompanyToSoe(1_000L, 1_000, long.MaxValue, out _), "company->soe full Int64 rejected");

            Check(CompanyCashMath.ComputeSoeToCompany(80_000L, 200_000L, 50_000, out int b1), "soe->company ok");
            CheckEq(b1, 80_000L, "soe->company exact amount");

            Check(CompanyCashMath.ComputeSoeToCompany(500_000L, 120_000L, 50_000, out int b2), "soe->company clamps to soeBalance");
            CheckEq(b2, 120_000L, "soe->company clamped amount");

            Check(CompanyCashMath.ComputeSoeToCompany(1_000L, 5_000L, int.MaxValue - 250, out int b3), "soe->company clamps to Int32 headroom");
            CheckEq(b3, 250L, "soe->company Int32 headroom");
            Check(CompanyCashMath.ComputeSoeToCompany(3_000_000_000L, 5_000_000_000L, -1_000_000_000, out int b4), "soe->company negative cash clamps to int.MaxValue without overflow");
            CheckEq(b4, (long)int.MaxValue, "soe->company negative cash capped at int.MaxValue");
            Check(!CompanyCashMath.ComputeSoeToCompany(1_000L, 5_000L, int.MaxValue, out _), "soe->company full Int32 rejected");
            Check(!CompanyCashMath.ComputeSoeToCompany(1_000L, 0L, 0, out _), "soe->company zero balance rejected");

            // 国库 <-> 国企互转
            Check(CompanyCashMath.ComputeTreasuryToSoe(50_000L, 120_000L, 10_000L, out long ts1), "treasury->soe ok");
            CheckEq(ts1, 50_000L, "treasury->soe exact");
            Check(CompanyCashMath.ComputeTreasuryToSoe(200_000L, 120_000L, 10_000L, out long ts2), "treasury->soe clamps to treasury");
            CheckEq(ts2, 120_000L, "treasury->soe clamped");
            Check(CompanyCashMath.ComputeTreasuryToSoe(1_000L, 5_000L, long.MaxValue - 100L, out long ts3), "treasury->soe clamps to Int64 room");
            CheckEq(ts3, 100L, "treasury->soe Int64 room");

            Check(CompanyCashMath.ComputeSoeToTreasury(50_000L, 120_000L, 80_000L, 10_000L, out long st1), "soe->treasury respects 30d reserve");
            CheckEq(st1, 40_000L, "soe->treasury capped to above reserve");
            Check(!CompanyCashMath.ComputeSoeToTreasury(10_000L, 80_000L, 80_000L, 10_000L, out _), "soe->treasury blocked at reserve");

            // 千分比换算 / 最低薪资补差 / 员工编制
            CheckEq(CompanyCashMath.ComputePercentAmount(100_000L, 250), 25_000L, "25% of 100k");
            CheckEq(CompanyCashMath.ComputePercentAmount(long.MaxValue, 1000), long.MaxValue, "100% of Int64 max");
            CheckEq(CompanyCashMath.ComputePercentAmount(100_000L, 0), 0L, "0% -> 0");
            CheckEq(CompanyCashMath.ComputeWageTopUp(1800, 2500), 700L, "wage top up when below min");
            CheckEq(CompanyCashMath.ComputeWageTopUp(3000, 2500), 0L, "no top up when above min");
            CheckEq(CompanyCashMath.ComputeEffectiveMaxWorkers(50, 20, 12), 50L, "custom max workers applied");
            CheckEq(CompanyCashMath.ComputeEffectiveMaxWorkers(10, 20, 35), 35L, "protected workers floor overrides lower custom");
            CheckEq(CompanyCashMath.ComputeEffectiveMaxWorkers(999, 20, 0), 500L, "custom workers clamped to 500");
            CheckEq(CompanyCashMath.ComputeEffectiveMaxWorkers(0, 24, 10), 24L, "auto mode uses vanilla");
            // 回归（v0.2.1 P1-1）：曾把自定义编制调到 500，再切回「跟随原版」必须回到快照值 24，
            // 而不是把已被改写的 500 当成原版值。快照由调用方持久化，这里只验证纯函数口径。
            CheckEq(CompanyCashMath.ComputeEffectiveMaxWorkers(500, 24, 0), 500L, "custom raises above vanilla");
            CheckEq(CompanyCashMath.ComputeEffectiveMaxWorkers(0, 24, 0), 24L, "auto restores vanilla snapshot after custom was used");
            CheckEq(CompanyCashMath.ComputeEffectiveMaxWorkers(0, 24, 40), 40L, "auto still respects protected floor");
        }

        private static void TestFormatMoney()
        {
            CheckEqStr(TransferMath.FormatMoney(500L), "500", "small");
            CheckEqStr(TransferMath.FormatMoney(15_000L), "1.5万", "wan");
            CheckEqStr(TransferMath.FormatMoney(150_000_000L), "1.5亿", "yi");
            CheckEqStr(TransferMath.FormatMoney(1_500_000_000_000L), "1.5万亿", "wanyi");
            CheckEqStr(TransferMath.FormatMoney(-15_000L), "-1.5万", "negative");
        }

        private static void CheckEqStr(string actual, string expected, string name)
        {
            if (actual == expected) { s_Passed++; }
            else { s_Failed++; Console.WriteLine($"  FAIL: {name} (expected '{expected}', actual '{actual}')"); }
        }
    }
}
