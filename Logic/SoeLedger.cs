using Game.Simulation;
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
                m_Day = SoeClock.GetCurrentDay(em.World),
                m_Kind = kind,
                m_Scope = scope,
                m_Building = building,
                m_Amount = amount,
                m_BalanceAfter = balanceAfter,
            });
        }
    }

    /// <summary>
    /// 使用当前世界的模拟帧，暂停和读档后的操作也能得到正确的日期。
    /// 与 CS2 原版 TimeSystem.kTicksPerDay = 262144 对齐：1 游戏日/月 = 262,144 帧。
    /// </summary>
    public static class SoeClock
    {
        public static uint DayAtFrame(uint frame) => frame / TimeSystem.kTicksPerDay;

        public static uint GetCurrentDay(World world) =>
            DayAtFrame(world.GetExistingSystemManaged<SimulationSystem>()?.frameIndex ?? 0u);
    }
}
