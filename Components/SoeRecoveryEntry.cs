using Colossal.Serialization.Entities;
using Unity.Entities;

namespace StateOwnedEnterprise
{
    // A demolished enterprise's balance waits here if the treasury is full.
    public struct SoeRecoveryEntry : IBufferElementData, ISerializable
    {
        public long m_Amount;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(m_Amount);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out m_Amount);
        }
    }
}
