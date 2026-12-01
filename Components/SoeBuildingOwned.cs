using Colossal.Serialization.Entities;
using Game.Companies;
using Unity.Entities;

namespace StateOwnedEnterprise
{
    /// <summary>
    /// 国企权威记录，挂在**建筑实体**上。
    ///
    /// 为什么权威数据挂建筑而不是公司：公司实体会被原版销毁重建
    /// （CompanyMoveAwaySystem 迁出、CompanyInitializeSystem 重初始化、BuyingCompanySystem 被收购），
    /// 挂在公司实体上的状态会在实体被销毁时静默丢失。建筑实体的生命周期更长，
    /// 公司换了一茬，账本还在，新公司入驻后按 m_Company 重新绑定即可自愈。
    /// </summary>
    // Keep the account on the entity until cleanup has moved its balance.
    public struct SoeBuildingOwned : ICleanupComponentData, ISerializable
    {
        public byte m_Version;

        /// <summary>当前关联的公司实体；Entity.Null 表示暂时无公司（等待入驻或已迁走）。</summary>
        public Entity m_Company;

        /// <summary>企业账户余额，Int64，权威。不会为负，缺口走 m_Arrears。</summary>
        public long m_Balance;

        /// <summary>欠付金额（>= 0）。</summary>
        public long m_Arrears;

        /// <summary>本企业累计上缴。</summary>
        public long m_LifetimeRemitted;

        /// <summary>本企业累计接受拨付。</summary>
        public long m_LifetimeSubsidy;

        /// <summary>最近一次统计周期的收入快照。</summary>
        public long m_LastPeriodIncome;

        /// <summary>最近一期的运营成本，包括工资、房租、采购、税和公用服务费。</summary>
        public long m_LastPeriodCost;

        /// <summary>上个月的工资支出，用于算 30 天保留金与薪酬倍率差额。</summary>
        public long m_LastMonthWage;

        /// <summary>上个月的利润（原版 CompanyStatisticData.m_Profit）。</summary>
        public int m_LastMonthProfit;

        /// <summary>利润上缴比例 0..100，默认 60。</summary>
        public byte m_DividendRate;

        /// <summary>工资倍率 ×100，范围 5000..20000（50%~200%），默认 10000。</summary>
        public ushort m_WageMultiplier;

        /// <summary>生产/服务强度 50..150，默认 100。</summary>
        public byte m_ProdIntensity;

        /// <summary>亏损容忍期（游戏日），默认 30。</summary>
        public byte m_LossToleranceDays;

        /// <summary>连续亏损计数（单位：结算月）。</summary>
        public ushort m_DaysInLoss;

        /// <summary>bit0=铁饭碗 bit1=出口优先 bit2=本地优先雇佣 bit3=闲置处置
        /// bit4=价格管控 bit5=环保约束 bit6=自动压工资 bit7=自动减产</summary>
        public int m_Flags;

        /// <summary>上次结算所处的游戏日序号。</summary>
        public uint m_LastSettleDay;

        public const byte CurrentVersion = 1;

        public const int FlagIronRiceBowl = 1 << 0;
        public const int FlagExportPriority = 1 << 1;
        public const int FlagLocalHirePriority = 1 << 2;
        public const int FlagIdleAssetDisposal = 1 << 3;
        public const int FlagPriceControl = 1 << 4;
        public const int FlagEnvironmentConstraint = 1 << 5;
        public const int FlagAutoCutWage = 1 << 6;
        public const int FlagAutoCutProduction = 1 << 7;

        public bool Has(int flag) => (m_Flags & flag) != 0;

        public void Set(int flag, bool value)
        {
            m_Flags = value ? (m_Flags | flag) : (m_Flags & ~flag);
        }

        internal void CaptureStatistics(CompanyStatisticData stat)
        {
            m_LastPeriodIncome = stat.m_Income;
            m_LastMonthProfit = stat.m_Profit;
            m_LastMonthWage = stat.m_WagePaid;
            m_LastPeriodCost = (long)stat.m_WagePaid + stat.m_RentPaid + stat.m_CostBuyResource
                + stat.m_TaxPaid + stat.m_ElectricityPaid + stat.m_WaterPaid
                + stat.m_SewagePaid + stat.m_GarbagePaid;
        }

        public static SoeBuildingOwned CreateDefault(Entity company, uint day)
        {
            return new SoeBuildingOwned
            {
                m_Version = CurrentVersion,
                m_Company = company,
                m_Balance = 0L,
                m_Arrears = 0L,
                m_DividendRate = 60,
                m_WageMultiplier = 10000,   // 100%
                m_ProdIntensity = 100,
                m_LossToleranceDays = 30,
                m_DaysInLoss = 0,
                // 默认开启：铁饭碗、自动压工资、自动减产
                m_Flags = FlagIronRiceBowl | FlagAutoCutWage | FlagAutoCutProduction,
                m_LastSettleDay = day,
            };
        }

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(CurrentVersion);
            writer.Write(m_Company);
            writer.Write(m_Balance);
            writer.Write(m_Arrears);
            writer.Write(m_LifetimeRemitted);
            writer.Write(m_LifetimeSubsidy);
            writer.Write(m_LastPeriodIncome);
            writer.Write(m_LastPeriodCost);
            writer.Write(m_LastMonthWage);
            writer.Write(m_LastMonthProfit);
            writer.Write(m_DividendRate);
            writer.Write(m_WageMultiplier);
            writer.Write(m_ProdIntensity);
            writer.Write(m_LossToleranceDays);
            writer.Write(m_DaysInLoss);
            writer.Write(m_Flags);
            writer.Write(m_LastSettleDay);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out m_Version);
            reader.Read(out m_Company);
            reader.Read(out m_Balance);
            reader.Read(out m_Arrears);
            reader.Read(out m_LifetimeRemitted);
            reader.Read(out m_LifetimeSubsidy);
            reader.Read(out m_LastPeriodIncome);
            reader.Read(out m_LastPeriodCost);
            reader.Read(out m_LastMonthWage);
            reader.Read(out m_LastMonthProfit);
            reader.Read(out m_DividendRate);
            reader.Read(out m_WageMultiplier);
            reader.Read(out m_ProdIntensity);
            reader.Read(out m_LossToleranceDays);
            reader.Read(out m_DaysInLoss);
            reader.Read(out m_Flags);
            reader.Read(out m_LastSettleDay);

            // 布局变更时在这里按 m_Version 分支（v1 为初始布局，v0.2.2 未新增字段）。
            if (m_Version > CurrentVersion)
            {
                Mod.Log?.Warn($"[SOE] SoeBuildingOwned: unsupported format version {m_Version}, values may be misaligned");
                m_Version = CurrentVersion;
            }
        }
    }
}
