using System;
using Colossal.Serialization.Entities;
using Unity.Entities;

namespace StateOwnedEnterprise
{
    /// <summary>
    /// 国企单建筑员工编制配置，挂在建筑实体上（独立组件，保证旧档无缝兼容）。
    /// m_CustomMaxWorkers == 0 表示跟随原版编制；1..500 表示玩家自定义目标员工数。
    /// m_VanillaMaxWorkers 记录 m_VanillaCompany 的原版编制上限。
    /// </summary>
    public struct SoeEnterpriseEmployment : IComponentData, ISerializable
    {
        public byte m_Version;
        public int m_CustomMaxWorkers;
        public ushort m_VanillaMaxWorkers;
        public Entity m_VanillaCompany;

        public const byte CurrentVersion = 3;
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

        internal bool BindCompany(Entity company, Entity previousCompany, int currentMax)
        {
            if (m_Version == CurrentVersion && company == m_VanillaCompany) return false;
            bool migrateSnapshot = m_Version == 2 && m_VanillaMaxWorkers > 0 && company == previousCompany;
            m_VanillaCompany = company;
            if (!migrateSnapshot) m_VanillaMaxWorkers = (ushort)Math.Max(0, Math.Min(ushort.MaxValue, currentMax));
            m_Version = CurrentVersion;
            return true;
        }

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            byte version = m_Version == 2 ? (byte)2 : CurrentVersion;
            writer.Write(version);
            writer.Write(m_CustomMaxWorkers);
            writer.Write(m_VanillaMaxWorkers);
            if (version >= 3) writer.Write(m_VanillaCompany);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out m_Version);
            reader.Read(out m_CustomMaxWorkers);

            m_VanillaMaxWorkers = 0;
            m_VanillaCompany = Entity.Null;
            if (m_Version >= 2) reader.Read(out m_VanillaMaxWorkers);
            if (m_Version >= 3) reader.Read(out m_VanillaCompany);
            if (m_Version > CurrentVersion)
                Mod.Log?.Warn($"[SOE] SoeEnterpriseEmployment: unsupported format version {m_Version}");

            if (m_CustomMaxWorkers < 0) m_CustomMaxWorkers = 0;
            if (m_CustomMaxWorkers > MaxAllowedWorkers) m_CustomMaxWorkers = MaxAllowedWorkers;
        }
    }
}