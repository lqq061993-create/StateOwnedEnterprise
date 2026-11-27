using Unity.Entities;

namespace StateOwnedEnterprise
{
    /// <summary>
    /// 流水写入工具。环形覆盖：超过 MaxEntries 时整体左移一条再写末尾。
    /// 累计值存在 SoeTreasury / SoeBuildingOwned 的 m_Lifetime* 字段，因此覆盖旧记录不会丢总额。
    /// </summary>
    public static class SoeLedger
    {
        public static void Append(
            EntityManager em,
            Entity city,
            byte kind,
            byte scope,
            Entity building,
            long amount,
            long balanceAfter)
        {
            if (city == Entity.Null || !em.Exists(city)) return;
            if (!em.HasBuffer<SoeLedgerEntry>(city)) return;

            DynamicBuffer<SoeLedgerEntry> buffer = em.GetBuffer<SoeLedgerEntry>(city);

            // 环形覆盖
            if (buffer.Length >= SoeLedgerEntry.MaxEntries)
            {
                buffer.RemoveAt(0);
            }

            buffer.Add(new SoeLedgerEntry
            {
                m_Day = SoeClock.CurrentDay,
                m_Kind = kind,
                m_Scope = scope,
                m_Building = building,
                m_Amount = amount,
                m_BalanceAfter = balanceAfter,
            });
        }
    }

    /// <summary>
    /// 共享的游戏日时钟。由 SoeEconomySystem 每帧刷新，供其它系统与流水读取。
    /// 与 CS2 原版 TimeSystem.kTicksPerDay = 262144 对齐：1 游戏日/月 = 262,144 帧。
    /// </summary>
    public static class SoeClock
    {
        /// <summary>每日结算周期数（与原版 TimeSystem.kTicksPerDay 对齐，每日 1 次）。</summary>
        public const int PeriodsPerDay = 1;

        /// <summary>单周期帧数（TimeSystem.kTicksPerDay = 262144）。</summary>
        public const int FramesPerPeriod = 262144;

        /// <summary>当前游戏日序号，由 SoeEconomySystem 每帧写入。</summary>
        public static uint CurrentDay;
    }
}
