using Colossal.Serialization.Entities;
using Unity.Entities;

namespace StateOwnedEnterprise
{
    // The household is the payee even if its employee changes jobs before settlement.
    public struct SoeWageDebt : IBufferElementData, ISerializable
    {
        public Entity Household;
        public long Amount;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(Household);
            writer.Write(Amount);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out Household);
            reader.Read(out Amount);
        }

        internal static long Outstanding(EntityManager em, Entity building, long otherArrears = 0)
        {
            if (!em.HasBuffer<SoeWageDebt>(building)) return otherArrears;
            long total = System.Math.Max(0L, otherArrears);
            foreach (var entry in em.GetBuffer<SoeWageDebt>(building, true))
            {
                if (entry.Amount <= 0) continue;
                if (long.MaxValue - total < entry.Amount) return long.MaxValue;
                total += entry.Amount;
            }
            return total;
        }
    }
}
