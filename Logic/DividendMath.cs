using System;

namespace StateOwnedEnterprise.Logic
{
    /// <summary>
    /// 国企结算纯逻辑：上缴、补贴、欠付、兜底降档、保留金。
    ///
    /// 关键事实（反编译 Game.dll 核实）：CompanyStatisticData 的 m_Income / m_Profit / m_WagePaid
    /// 等字段在每个统计周期开始时被清零再重算（CompanyEconomyStatisticJob.Execute 里
    /// ldc.i4.0 + stfld 连续清零），它们是「当期值」不是累加器，因此**不能取差值**。
    /// 本模块只消费原版已经算好的当期结果。
    /// </summary>
    public static class DividendMath
    {
        /// <summary>保留金：30 天运营资金 = 上月工资 + 当期成本折算。不可关闭。</summary>
        public static long ComputeReserve(long lastMonthWage, long lastPeriodCost, int periodsPerDay)
        {
            long wage = lastMonthWage < 0L ? 0L : lastMonthWage;
            long cost = lastPeriodCost < 0L ? 0L : lastPeriodCost;
            // lastPeriodCost 是单个统计周期的成本，乘以 periodsPerDay 得到一天，再乘 30 天。
            long daily = 0L;
            if (periodsPerDay > 0 && cost > 0L)
            {
                long mul = (long)cost * periodsPerDay;
                daily = mul < 0L ? long.MaxValue : mul;
            }
            long monthly = daily > 0L && daily > (long.MaxValue / 30) ? long.MaxValue : daily * 30L;
            if (wage > 0L && monthly > long.MaxValue - wage) return long.MaxValue;
            return wage + monthly;
        }

        /// <summary>月度准备金：取上月工资与当期月总成本中的较大值（非负）。</summary>
        public static long ComputeMonthlyReserve(long lastMonthWage, long lastMonthTotalCost)
        {
            return Math.Max(Math.Max(0L, lastMonthWage), Math.Max(0L, lastMonthTotalCost));
        }

        /// <summary>可提取上限：余额减去保留金，不足则为 0。</summary>
        public static long ComputeMaxWithdraw(long balance, long reserve)
        {
            if (balance <= 0L) return 0L;
            if (reserve <= 0L) return balance;
            long result = balance - reserve;
            return result < 0L ? 0L : result;
        }

        /// <summary>按上缴比例计算应上缴金额（盈利为正时才有意义）。</summary>
        public static long ComputeRemit(long profit, byte dividendRate)
        {
            if (profit <= 0L) return 0L;
            int rate = dividendRate > 100 ? 100 : dividendRate;
            if (rate <= 0) return 0L;
            return profit / 100L * rate + (profit % 100L) * rate / 100L;
        }

        /// <summary>
        /// 计算亏损需要补足的金额：亏损额 + 已有欠付。
        /// </summary>
        public static long ComputeSubsidyNeed(long profit, long arrears)
        {
            long deficit = profit < 0L ? (profit == long.MinValue ? long.MaxValue : -profit) : 0L;
            long existing = arrears < 0L ? 0L : arrears;
            if (deficit > long.MaxValue - existing) return long.MaxValue;
            return deficit + existing;
        }

        /// <summary>
        /// 按可用国库余额分摊补贴。返回「实际拨付」与「结转欠付」。
        /// </summary>
        public static void SplitSubsidy(long need, long treasuryBalance, out long paid, out long carriedArrears)
        {
            if (need <= 0L)
            {
                paid = 0L;
                carriedArrears = 0L;
                return;
            }
            long available = treasuryBalance < 0L ? 0L : treasuryBalance;
            if (available >= need)
            {
                paid = need;
                carriedArrears = 0L;
            }
            else
            {
                paid = available;
                carriedArrears = need - available;
            }
        }

        /// <summary>
        /// 亏损兜底的档位判定。
        /// </summary>
        public static LossTier EvaluateLossTier(ushort daysInLoss, byte toleranceDays)
        {
            if (daysInLoss == 0) return LossTier.None;
            if (daysInLoss > toleranceDays) return LossTier.Alert;
            if (daysInLoss > 7) return LossTier.CutProduction;
            return LossTier.CutWage;
        }

        /// <summary>
        /// 自动压工资：每 7 天降 500（即 5 个百分点），下限 5000（50%）。
        /// </summary>
        public static ushort StepWageDown(ushort current, bool allowAutoCut)
        {
            if (!allowAutoCut) return current;
            int next = current - 500;
            if (next < 5000) next = 5000;
            return (ushort)next;
        }

        /// <summary>自动恢复工资：每 7 天升 500，回到设定值为止。</summary>
        public static ushort StepWageUp(ushort current, ushort target)
        {
            if (current >= target) return target;
            int next = current + 500;
            if (next > target) next = target;
            return (ushort)next;
        }

        /// <summary>自动减产：每 7 天降 10，下限 50。</summary>
        public static byte StepProductionDown(byte current, bool allowAutoCut)
        {
            if (!allowAutoCut) return current;
            int next = current - 10;
            if (next < 50) next = 50;
            return (byte)next;
        }

        /// <summary>自动恢复产量：每 7 天升 10，回到设定值为止。</summary>
        public static byte StepProductionUp(byte current, byte target)
        {
            if (current >= target) return target;
            int next = current + 10;
            if (next > target) next = target;
            return (byte)next;
        }

        /// <summary>把游戏帧数折算成游戏日序号。</summary>
        public static uint FrameToDay(uint frameIndex, int periodsPerDay, int framesPerPeriod)
        {
            long framesPerDay = (long)periodsPerDay * framesPerPeriod;
            if (framesPerDay <= 0L) return 0u;
            long day = frameIndex / framesPerDay;
            return day > uint.MaxValue ? uint.MaxValue : (uint)day;
        }

        /// <summary>
        /// 单个结算周期的纯逻辑账本结算（不依赖 Unity）。
        /// </summary>
        public static void SettlePeriod(
            long profit,
            byte dividendRate,
            long lastMonthWage,
            long lastPeriodCost,
            bool autoRemit,
            bool autoSubsidy,
            bool allowAutoCutWage,
            bool allowAutoCutProd,
            ushort targetWageMultiplier,
            byte lossToleranceDays,
            ref long balance,
            ref long arrears,
            ref ushort daysInLoss,
            ref ushort wageMultiplier,
            ref byte prodIntensity,
            ref long treasuryBalance,
            ref long pendingRemit,
            out long remitted,
            out long paidSubsidy,
            out long arrearsDelta,
            out long absorbedLoss)
        {
            remitted = 0L;
            paidSubsidy = 0L;
            arrearsDelta = 0L;
            absorbedLoss = 0L;

            if (balance < 0L) balance = 0L;
            long oldArrears = arrears < 0L ? 0L : arrears;
            if (arrears < 0L) arrears = 0L;

            if (profit > 0L)
            {
                balance = SafeAdd(balance, profit);

                if (arrears > 0L && balance > 0L)
                {
                    long repay = arrears < balance ? arrears : balance;
                    balance -= repay;
                    arrears -= repay;
                }

                long due = ComputeRemit(profit, dividendRate);
                long reserve = ComputeMonthlyReserve(lastMonthWage, lastPeriodCost);
                long avail = ComputeMaxWithdraw(balance, reserve);
                long actualRemit = due < avail ? due : avail;

                if (actualRemit > 0L)
                {
                    if (autoRemit)
                    {
                        if (TransferMath.TryAdd(treasuryBalance, actualRemit, out long nextTreasury))
                        {
                            balance -= actualRemit;
                            treasuryBalance = nextTreasury;
                            remitted = actualRemit;
                        }
                    }
                    else
                    {
                        if (TransferMath.TryAdd(pendingRemit, actualRemit, out long nextPending))
                        {
                            balance -= actualRemit;
                            pendingRemit = nextPending;
                            remitted = actualRemit;
                        }
                    }
                }

                daysInLoss = 0;
                wageMultiplier = StepWageUp(wageMultiplier, targetWageMultiplier);
                prodIntensity = StepProductionUp(prodIntensity, 100);
                arrearsDelta = arrears - oldArrears;
                return;
            }

            if (profit == 0L)
            {
                daysInLoss = 0;
                return;
            }

            if (daysInLoss < ushort.MaxValue) daysInLoss++;

            long loss = profit == long.MinValue ? long.MaxValue : -profit;
            long lossReserve = ComputeMonthlyReserve(lastMonthWage, lastPeriodCost);
            long lossAvail = ComputeMaxWithdraw(balance, lossReserve);
            long absorbed = loss < lossAvail ? loss : lossAvail;
            if (absorbed > 0L)
            {
                balance -= absorbed;
            }
            absorbedLoss = absorbed;
            long netLoss = loss - absorbed;

            long need = ComputeSubsidyNeed(-netLoss, arrears);
            if (need > 0L)
            {
                if (autoSubsidy)
                {
                    SplitSubsidy(need, treasuryBalance, out long paid, out long carried);
                    if (paid > 0L)
                    {
                        treasuryBalance -= paid;
                        paidSubsidy = paid;
                    }
                    arrears = carried;
                }
                else
                {
                    arrears = need;
                }
            }

            arrearsDelta = arrears - oldArrears;

            LossTier tier = EvaluateLossTier(daysInLoss, lossToleranceDays);
            if (tier >= LossTier.CutWage)
            {
                wageMultiplier = StepWageDown(wageMultiplier, allowAutoCutWage);
            }
            if (tier >= LossTier.CutProduction)
            {
                prodIntensity = StepProductionDown(prodIntensity, allowAutoCutProd);
            }
        }

        private static long SafeAdd(long a, long b)
        {
            return TransferMath.TryAdd(a, b, out long r) ? r : (b >= 0L ? long.MaxValue : long.MinValue);
        }
    }

    public enum LossTier
    {
        None = 0,
        CutWage = 1,
        CutProduction = 2,
        Alert = 3,
    }
}
