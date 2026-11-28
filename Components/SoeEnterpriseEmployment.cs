using Colossal.Serialization.Entities;
using Unity.Entities;

namespace StateOwnedEnterprise
{
    /// <summary>
    /// 国企单建筑员工编制配置，挂在建筑实体上（独立组件，保证旧档无缝兼容）。
    /// m_CustomMaxWorkers == 0 表示跟随原版编制；1..500 表示玩家自定义目标员工数。
    /// </summary>
    public struct SoeEnterpriseEmployment : IComponentData, ISerializable
    {
        public byte m_Version;
        public int m_CustomMaxWorkers;

        public const byte CurrentVersion = 1;
        public const int MaxAllowedWorkers = 500;

        public static SoeEnterpriseEmployment CreateDefault()
        {
            return new SoeEnterpriseEmployment
            {
                m_Version = CurrentVersion,
                m_CustomMaxWorkers = 0,
            };
        }

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(CurrentVersion);
            writer.Write(m_CustomMaxWorkers);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out m_Version);
            reader.Read(out m_CustomMaxWorkers);
            if (m_CustomMaxWorkers < 0) m_CustomMaxWorkers = 0;
            if (m_CustomMaxWorkers > MaxAllowedWorkers) m_CustomMaxWorkers = MaxAllowedWorkers;
        }
    }
}
