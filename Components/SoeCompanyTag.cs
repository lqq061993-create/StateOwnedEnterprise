using Colossal.Serialization.Entities;
using Unity.Entities;

namespace StateOwnedEnterprise
{
    /// <summary>
    /// 公司侧的缓存标记，挂在**公司实体**上。
    ///
    /// 这里刻意只放一个指向建筑的回指，不放任何权威数据：公司实体会被原版销毁重建
    /// （见 SoeBuildingOwned 注释），丢了这个标记只是丢缓存，
    /// SoeCleanupSystem 会按建筑侧的 SoeBuildingOwned 重新绑定。
    /// </summary>
    public struct SoeCompanyTag : IComponentData, ISerializable
    {
        public byte m_Version;

        /// <summary>权威记录所在的建筑实体。</summary>
        public Entity m_Building;

        public const byte CurrentVersion = 1;

        public static SoeCompanyTag CreateDefault(Entity building)
        {
            return new SoeCompanyTag
            {
                m_Version = CurrentVersion,
                m_Building = building,
            };
        }

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(CurrentVersion);
            writer.Write(m_Building);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out m_Version);
            reader.Read(out m_Building);
        }
    }
}
