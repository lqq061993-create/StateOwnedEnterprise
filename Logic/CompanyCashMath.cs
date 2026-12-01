using System;

namespace StateOwnedEnterprise.Logic
{
    /// <summary>
    /// 三方账户互转（公司原版现金 ↔ 国企账户 ↔ 国库）、比例换算、最低薪资补差与编制钳位的纯计算逻辑。
    /// 不依赖 Unity/游戏程序集，可离线单测。
    /// </summary>
    public static class CompanyCashMath
    {
        public const int MaxCustomWorkers = 500;

        /// <summary>
        /// 计算「公司原版资金 → 国企账户」实际可转金额（1:1 守恒，不溢出 Int64）。
        /// </summary>
        public static bool ComputeCompanyToSoe(long requested, int companyCash, long soeBalance, out long actual)
        {
            actual = 0L;
            if (requested <= 0L || companyCash <= 0) return false;

            long available = companyCash;
            long amount = requested < available ? requested : available;

            if (soeBalance > 0L)
            {
                long room = long.MaxValue - soeBalance;
                if (room <= 0L) return false;
                if (amount > room) amount = room;
            }

            if (amount <= 0L) return false;
            actual = amount;
            return true;
        }

        /// <summary>
        /// 计算「国企账户 → 公司原版资金」实际可转金额（受限于原版 Int32 现金上限 int.MaxValue）。
        /// </summary>
        public static bool ComputeSoeToCompany(long requested, long soeBalance, int companyCash, out int actual)
        {
            actual = 0;
            if (requested <= 0L || soeBalance <= 0L) return false;

            long headroom = (long)int.MaxValue - (long)companyCash;
            if (headroom <= 0L) return false;

            long capped = requested < soeBalance ? requested : soeBalance;
            if (capped > headroom) capped = headroom;
            if (capped > int.MaxValue) capped = int.MaxValue;
            if (capped <= 0L) return false;

            actual = (int)capped;
            return true;
        }

        /// <summary>
        /// 计算「国库 → 国企账户」注资实际可转金额（1:1 守恒，不溢出 Int64）。
        /// </summary>
        public static bool ComputeTreasuryToSoe(long requested, long treasuryBalance, long soeBalance, out long actual)
        {
            actual = 0L;
            if (requested <= 0L || treasuryBalance <= 0L) return false;

            long amount = requested < treasuryBalance ? requested : treasuryBalance;
            if (soeBalance > 0L)
            {
                long room = long.MaxValue - soeBalance;
                if (room <= 0L) return false;
                if (amount > room) amount = room;
            }

            if (amount <= 0L) return false;
            actual = amount;
            return true;
        }

        /// <summary>
        /// 计算「国企账户 → 国库」提取实际可转金额（强制锁定 30 天运营准备金，且不溢出国库 Int64）。
        /// </summary>
        public static bool ComputeSoeToTreasury(
            long requested,
            long soeBalance,
            long reserve,
            long treasuryBalance,
            out long actual)
        {
            actual = 0L;
            if (requested <= 0L || soeBalance <= 0L) return false;

            long maxWithdrawable = DividendMath.ComputeMaxWithdraw(soeBalance, reserve);
            if (maxWithdrawable <= 0L) return false;

            long amount = requested < maxWithdrawable ? requested : maxWithdrawable;
            if (treasuryBalance > 0L)
            {
                long room = long.MaxValue - treasuryBalance;
                if (room <= 0L) return false;
                if (amount > room) amount = room;
            }

            if (amount <= 0L) return false;
            actual = amount;
            return true;
        }

        /// <summary>
        /// 按千分比（0..1000）无溢出换算可用金额。
        /// </summary>
        public static long ComputePercentAmount(long available, int permille)
        {
            if (available <= 0L || permille <= 0) return 0L;
            int p = permille > 1000 ? 1000 : permille;
            if (p == 1000) return available;
            return (available / 1000L) * p + ((available % 1000L) * p) / 1000L;
        }

        /// <summary>
        /// 计算单个员工的最低薪资补差（原版月薪低于最低薪资标准时返回差额，否则为 0）。
        /// </summary>
        public static long ComputeWageTopUp(int vanillaWage, int minWage)
        {
            if (minWage <= 0) return 0L;
            long baseWage = vanillaWage < 0 ? 0L : vanillaWage;
            return minWage > baseWage ? (long)minWage - baseWage : 0L;
        }

        /// <summary>
        /// 计算生效员工编制：自定义值在 1..500 内生效（0 表示跟随原版），且绝不低于当前受保护在职人数。
        /// <para>
        /// vanillaMaxWorkers 必须是**接管前**的原版编制上限（见 SoeEnterpriseEmployment.m_VanillaMaxWorkers）。
        /// 传入当前已被模组改写过的 WorkProvider.m_MaxWorkers 会让「跟随原版」失效——
        /// 因为 0 分支会把它当成原版值原样返回（v0.2.1 缺陷，见 docs/code-review-v0.2.1.md P1-1）。
        /// 快照未知时传当前值即可：目标等于现值，调用方不应再写回。
        /// </para>
        /// </summary>
        public static int ComputeEffectiveMaxWorkers(int customMaxWorkers, int vanillaMaxWorkers, int protectedCount)
        {
            int target;
            if (customMaxWorkers > 0)
            {
                target = customMaxWorkers > MaxCustomWorkers ? MaxCustomWorkers : customMaxWorkers;
            }
            else
            {
                target = vanillaMaxWorkers < 1 ? 1 : vanillaMaxWorkers;
            }

            int floor = protectedCount < 0 ? 0 : protectedCount;
            return target < floor ? floor : target;
        }
    }
}
