using Colossal.Serialization.Entities;
using Unity.Entities;

namespace StateOwnedEnterprise
{
    /// <summary>
    /// 国企单建筑员工编制配置，挂在建筑实体上（独立组件，保证旧档无缝兼容）。
    /// m_CustomMaxWorkers == 0 表示跟随原版编制；1..500 表示玩家自定义目标员工数。
    /// m_VanillaMaxWorkers 记录接管前的原版编制上限；0 表示未知（v1 旧档，
    /// 或接管时公司还没有 WorkProvider）。未知时「跟随原版」保持现值不动，避免误裁员工。
    /// </summary>
    public struct SoeEnterpriseEmployment : IComponentData, ISerializable
    {
        public byte m_Version;
        public int m_CustomMaxWorkers;
        public ushort m_VanillaMaxWorkers;

        public const byte CurrentVersion = 2;
        public const int MaxAllowedWorkers = 500;

        public static SoeEnterpriseEmployment CreateDefault()
        {
            return new SoeEnterpriseEmployment
            {
                m_Version = CurrentVersion,
                m_CustomMaxWorkers = 0,
                m_VanillaMaxWorkers = 0,
            };
        }

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(CurrentVersion);
            writer.Write(m_CustomMaxWorkers);
            writer.Write(m_VanillaMaxWorkers);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out m_Version);
            reader.Read(out m_CustomMaxWorkers);

            // v1 → v2：v1 没有原版上限快照，只能标记为未知（0）。
            m_VanillaMaxWorkers = 0;
            if (m_Version >= 2)
            {
                reader.Read(out m_VanillaMaxWorkers);
            }
            else if (m_Version == 0 || m_Version == 1)
            {
                m_Version = CurrentVersion;
            }
            else
            {
                Mod.Log?.Warn($"[SOE] SoeEnterpriseEmployment: unsupported format version {m_Version}");
                m_Version = CurrentVersion;
            }

            if (m_CustomMaxWorkers < 0) m_CustomMaxWorkers = 0;
            if (m_CustomMaxWorkers > MaxAllowedWorkers) m_CustomMaxWorkers = MaxAllowedWorkers;
        }
    }
}