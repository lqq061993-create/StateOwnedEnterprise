using System;
using System.Globalization;

namespace StateOwnedEnterprise.Logic
{
    /// <summary>
    /// 金额换算与分批纯逻辑。全部不依赖 Unity/游戏程序集，可离线单测。
    /// </summary>
    public static class TransferMath
    {
        /// <summary>
        /// 单帧转账上限。原版 PlayerMoney.m_Money 是 Int32 且 Add 内部 clamp 在 ±20 亿，
        /// 留 1 亿余量防止与同帧其它收支叠加后被静默截断。
        /// </summary>
        public const long MaxTransferPerStep = 1_900_000_000L;

        /// <summary>原版资金硬上限，用于把 Int64 金额折算成可落地到 PlayerMoney 的分片。</summary>
        public const long PlayerMoneyCap = 2_000_000_000L;

        /// <summary>
        /// 把一次请求拆成若干不超过 MaxTransferPerStep 的分片。
        /// 返回需要执行的分片数（不含 0 金额）。amount &lt;= 0 返回 0。
        /// </summary>
        public static int CountSteps(long amount)
        {
            if (amount <= 0L) return 0;
            long steps = 1L + (amount - 1L) / MaxTransferPerStep;
            if (steps > int.MaxValue) return int.MaxValue;
            return (int)steps;
        }

        /// <summary>
        /// 计算第 index 个分片应当转账的金额（从 0 开始）。
        /// 超出总额返回 0。
        /// </summary>
        public static long StepAmount(long amount, int index)
        {
            if (amount <= 0L || index < 0) return 0L;
            long consumed = (long)index * MaxTransferPerStep;
            if (consumed >= amount) return 0L;
            long remain = amount - consumed;
            return remain > MaxTransferPerStep ? MaxTransferPerStep : remain;
        }

        /// <summary>
        /// 存入方向的可转金额：不能超过当前城市资金，也不能非正。
        /// </summary>
        public static long ClampDeposit(long requested, long cityMoney)
        {
            if (requested <= 0L || cityMoney <= 0L) return 0L;
            return requested > cityMoney ? cityMoney : requested;
        }

        /// <summary>
        /// 取出方向的可转金额：不能超过国库余额，也不能非正。
        /// </summary>
        public static long ClampWithdraw(long requested, long treasuryBalance)
        {
            if (requested <= 0L || treasuryBalance <= 0L) return 0L;
            return requested > treasuryBalance ? treasuryBalance : requested;
        }

        public static bool TryParseAmount(string text, out long amount) =>
            long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out amount)
            && amount > 0L;

        /// <summary>
        /// 加法溢出保护：a + b 是否会超出 Int64。溢出时拒绝而不是静默截断。
        /// </summary>
        public static bool WouldOverflow(long a, long b)
        {
            if (b > 0L && a > long.MaxValue - b) return true;
            if (b < 0L && a < long.MinValue - b) return true;
            return false;
        }

        /// <summary>溢出安全的加法，溢出时返回 false 且不修改 result。</summary>
        public static bool TryAdd(long a, long b, out long result)
        {
            if (WouldOverflow(a, b))
            {
                result = a;
                return false;
            }
            result = a + b;
            return true;
        }

        /// <summary>
        /// 把大数字格式化成带中文单位的字符串：万 / 亿 / 万亿。
        /// 用于面板显示 Int64 级别余额。
        /// </summary>
        public static string FormatMoney(long amount)
        {
            long abs = amount < 0L ? (amount == long.MinValue ? long.MaxValue : -amount) : amount;
            string sign = amount < 0L ? "-" : string.Empty;

            if (abs < 10_000L) return sign + abs.ToString();

            if (abs < 100_000_000L)
                return sign + (abs / 10_000.0).ToString("0.##") + "万";

            if (abs < 1_000_000_000_000L)
                return sign + (abs / 100_000_000.0).ToString("0.##") + "亿";

            return sign + (abs / 1_000_000_000_000.0).ToString("0.##") + "万亿";
        }
    }
}
