using System;

namespace StateOwnedEnterprise.Logic
{
    /// <summary>
    /// 公司原版现金账户（Resources[Resource.Money], Int32）与国企账户（SoeBuildingOwned.m_Balance, Int64）
    /// 之间 1:1 互转的纯计算逻辑。不依赖 Unity/游戏程序集，可离线单测。
    /// </summary>
    public static class CompanyCashMath
    {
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
            if (capped <= 0L) return false;

            actual = (int)capped;
            return true;
        }
    }
}
