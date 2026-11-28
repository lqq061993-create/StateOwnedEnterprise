using Colossal.Serialization.Entities;
using Unity.Entities;

namespace StateOwnedEnterprise
{
    /// <summary>
    /// 国库/企业流水，挂在城市实体上的 DynamicBuffer。
    /// 环形覆盖，上限 256 条；累计值另存在 SoeTreasury / SoeBuildingOwned 的 m_Lifetime* 字段，
    /// 不依赖流水做统计，因此覆盖旧记录不丢总额。
    /// </summary>
    public struct SoeLedgerEntry : IBufferElementData, ISerializable
    {
        public uint m_Day;
        public byte m_Kind;
        public byte m_Scope;
        public Entity m_Building;
        public long m_Amount;
        public long m_BalanceAfter;

        public const byte CurrentVersion = 1;

        public const int MaxEntries = 256;

        // 流水种类
        public const byte KindDeposit = 1;      // 城市资金 → 国库
        public const byte KindWithdraw = 2;     // 国库 → 城市资金
        public const byte KindRemit = 3;        // 国企上缴
        public const byte KindSubsidy = 4;      // 国库补贴国企
        public const byte KindArrears = 5;      // 欠付记录
        public const byte KindCoverLoss = 6;    // 补亏
        public const byte KindWageDelta = 7;    // 工资补差
        public const byte KindConvert = 8;      // 转为国企
        public const byte KindCleanup = 9;      // 清理并回
        public const byte KindRevert = 10;      // 转回私营
        public const byte KindCompanyToSoe = 11; // 公司资金 → 国企账户
        public const byte KindSoeToCompany = 12; // 国企账户 → 公司资金
        public const byte KindTreasuryToSoe = 13; // 国库注资 → 国企账户
        public const byte KindSoeToTreasury = 14; // 国企账户 → 国库提取
        public const byte KindTransferCancelled = 15; // 转账未生效/被拒绝

        // 作用域
        public const byte ScopeTreasury = 0;
        public const byte ScopeCompany = 1;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(CurrentVersion);
            writer.Write(m_Day);
            writer.Write(m_Kind);
            writer.Write(m_Scope);
            writer.Write(m_Building);
            writer.Write(m_Amount);
            writer.Write(m_BalanceAfter);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out byte version);
            reader.Read(out m_Day);
            reader.Read(out m_Kind);
            reader.Read(out m_Scope);
            reader.Read(out m_Building);
            reader.Read(out m_Amount);
            reader.Read(out m_BalanceAfter);
        }
    }
}
