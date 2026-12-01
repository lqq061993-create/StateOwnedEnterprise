using Colossal.Serialization.Entities;
using Unity.Entities;

namespace StateOwnedEnterprise
{
    /// <summary>
    /// 国库账本，挂在城市实体上（CitySystem.City）。
    /// 余额用 Int64 承载：原版 PlayerMoney 是 Int32 且硬钳在 ±20 亿，
    /// 见 Game.City.PlayerMoney.Add 的 IL（add 之后立即 math::clamp(Int32,-2000000000,2000000000)）。
    /// 挂城市实体而不是自建单例：城市实体随存档走，不会留下孤儿实体。
    /// </summary>
    public struct SoeTreasury : IComponentData, ISerializable
    {
        /// <summary>结构版本，Deserialize 里必须真分支，不能只留字段。</summary>
        public byte m_Version;

        /// <summary>国库余额，钳制在 [0, long.MaxValue]。</summary>
        public long m_Balance;

        /// <summary>城市资金 → 国库 的累计额。</summary>
        public long m_LifetimeExchangeIn;

        /// <summary>国库 → 城市资金 的累计额。</summary>
        public long m_LifetimeExchangeOut;

        /// <summary>国企累计上缴。</summary>
        public long m_LifetimeRemitted;

        /// <summary>累计拨付国企。</summary>
        public long m_LifetimeSubsidy;

        /// <summary>已决定但尚未转进国库的待上缴池（自动上缴关闭时累积）。</summary>
        public long m_PendingRemit;

        /// <summary>上次结算所处的模拟日序号。</summary>
        public uint m_LastSettleDay;

        /// <summary>bit0=自动上缴(默认关闭) bit1=自动补亏(默认开启)。</summary>
        public byte m_Flags;

        public const byte FlagAutoRemit = 1 << 0;
        public const byte FlagAutoSubsidy = 1 << 1;

        public const byte CurrentVersion = 1;

        public bool AutoRemit
        {
            get => (m_Flags & FlagAutoRemit) != 0;
            set => m_Flags = (byte)(value ? (m_Flags | FlagAutoRemit) : (m_Flags & ~FlagAutoRemit));
        }

        public bool AutoSubsidy
        {
            get => (m_Flags & FlagAutoSubsidy) != 0;
            set => m_Flags = (byte)(value ? (m_Flags | FlagAutoSubsidy) : (m_Flags & ~FlagAutoSubsidy));
        }

        public static SoeTreasury CreateDefault()
        {
            return new SoeTreasury
            {
                m_Version = CurrentVersion,
                m_Balance = 0L,
                m_Flags = FlagAutoSubsidy, // 自动上缴默认关闭，自动补亏默认开启
            };
        }

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(CurrentVersion);
            writer.Write(m_Balance);
            writer.Write(m_LifetimeExchangeIn);
            writer.Write(m_LifetimeExchangeOut);
            writer.Write(m_LifetimeRemitted);
            writer.Write(m_LifetimeSubsidy);
            writer.Write(m_PendingRemit);
            writer.Write(m_LastSettleDay);
            writer.Write(m_Flags);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out m_Version);
            reader.Read(out m_Balance);
            reader.Read(out m_LifetimeExchangeIn);
            reader.Read(out m_LifetimeExchangeOut);
            reader.Read(out m_LifetimeRemitted);
            reader.Read(out m_LifetimeSubsidy);
            reader.Read(out m_PendingRemit);
            reader.Read(out m_LastSettleDay);
            reader.Read(out m_Flags);

            // 布局变更时在这里按 m_Version 分支（v1 为初始布局，v0.2.2 未新增字段）。
            if (m_Version > CurrentVersion)
            {
                Mod.Log?.Warn($"[SOE] SoeTreasury: unsupported format version {m_Version}, values may be misaligned");
                m_Version = CurrentVersion;
            }

            if (m_Balance < 0L) m_Balance = 0L;
        }
    }
}
