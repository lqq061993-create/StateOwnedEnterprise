using Colossal.Serialization.Entities;
using Unity.Entities;

namespace StateOwnedEnterprise
{
    /// <summary>
    /// 国企铁饭碗受保护在职员工花名册（挂在建筑实体上）。
    /// 仅当员工自然死亡/被删除，或建筑转为私企/拆除时才移出保护。
    /// </summary>
    public struct SoeProtectedEmployee : IBufferElementData, ISerializable
    {
        public Entity m_Worker;
        public byte m_Level;
        public byte m_Shift;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(m_Worker);
            writer.Write(m_Level);
            writer.Write(m_Shift);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out m_Worker);
            reader.Read(out m_Level);
            reader.Read(out m_Shift);
        }
    }
}
