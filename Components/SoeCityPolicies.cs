using Colossal.Serialization.Entities;
using Unity.Entities;

namespace StateOwnedEnterprise
{
    /// <summary>
    /// 全城国企专用政策，挂在城市实体上。独立组件以保证旧存档 100% 向后兼容。
    /// </summary>
    public struct SoeCityPolicies : IComponentData, ISerializable
    {
        public byte m_Version;
        public int m_PolicyFlags;
        public int m_MinWage;

        public const byte CurrentVersion = 1;

        public const int FlagIronRiceBowl = 1 << 0;            // 铁饭碗全员保障（防开除 + 防 MovingAway + 亏损冻结降薪）
        public const int FlagHireUnemployed = 1 << 1;          // 失业人口托底雇佣
        public const int FlagMinWageGuarantee = 1 << 2;        // 最低薪资保障（差额发放到员工家庭）
        public const int FlagEfficiencyBoost = 1 << 3;         // 稳产增效激励（+15% 效率，结算扣 5% 正利润）
        public const int FlagPriceControlConcession = 1 << 4;  // 民生保供让利（实际利润上缴比例 -20%）
        public const int FlagCashflowBailout = 1 << 5;         // 国库运营纾困（现金低于月成本 50% 自动补足）

        public const int DefaultMinWage = 2500;
        public const int MaxMinWage = 10000;
        public const int AllValidFlagsMask =
            FlagIronRiceBowl | FlagHireUnemployed | FlagMinWageGuarantee |
            FlagEfficiencyBoost | FlagPriceControlConcession | FlagCashflowBailout;

        public bool Has(int flag) => (m_PolicyFlags & flag) != 0;

        public void Set(int flag, bool value)
        {
            m_PolicyFlags = value ? (m_PolicyFlags | flag) : (m_PolicyFlags & ~flag);
        }

        public static SoeCityPolicies CreateDefault()
        {
            return new SoeCityPolicies
            {
                m_Version = CurrentVersion,
                m_PolicyFlags = FlagIronRiceBowl | FlagHireUnemployed | FlagMinWageGuarantee,
                m_MinWage = DefaultMinWage,
            };
        }

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(CurrentVersion);
            writer.Write(m_PolicyFlags);
            writer.Write(m_MinWage);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out m_Version);
            reader.Read(out m_PolicyFlags);
            reader.Read(out m_MinWage);

            // 布局变更时在这里按 m_Version 分支（v1 为初始布局，v0.2.2 未新增字段）。
            if (m_Version > CurrentVersion)
            {
                Mod.Log?.Warn($"[SOE] SoeCityPolicies: unsupported format version {m_Version}, values may be misaligned");
                m_Version = CurrentVersion;
            }
            m_PolicyFlags &= AllValidFlagsMask;
            if (m_MinWage < 0) m_MinWage = 0;
            if (m_MinWage > MaxMinWage) m_MinWage = MaxMinWage;
        }
    }
}
