using Colossal.Serialization.Entities;
using Game;
using Game.City;
using Game.Simulation;
using StateOwnedEnterprise.Logic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.Scripting;

namespace StateOwnedEnterprise.Systems
{
    public struct SoeTransferRequest
    {
        public enum Dir : byte
        {
            Deposit = 1,   // 城市资金 → 国库
            Withdraw = 2,  // 国库 → 城市资金
        }

        public Dir m_Direction;
        public long m_Remaining;
    }

    /// <summary>
    /// 国库 ↔ 城市资金 1:1 互换，超过单帧上限自动分批。
    ///
    /// 关键约束（反编译核实 Game.City.PlayerMoney）：
    ///   - m_Money 是私有 Int32，构造与 Add 内部都 clamp 在 ±2,000,000,000；
    ///   - money 属性**只有 getter**，没有 setter，改钱只能走 Add / Subtract（同为 public 实例方法）；
    ///   - m_Unlimited 是 public 字段，无限资金模式下 get_money() 恒返回 20 亿，
    ///     此模式下必须拒绝互换，否则会读出假数值把库账冲平。
    ///
    /// 并发：PlayerMoney 有多个写入者（如 ResourceProducerSystem/PlayerMoneyAddJob 经 NativeQueue 提交）。
    /// 本系统 UpdateAfter&lt;ResourceProducerSystem&gt;，并在写入前后各读一次做守恒断言；
    /// 断言不符只告警并把国库侧回滚，绝不吞钱。
    /// </summary>
    [Preserve]
    [UpdateAfter(typeof(ResourceProducerSystem))]
    public partial class SoeTransferSystem : GameSystemBase
    {
        private CitySystem m_CitySystem;

        private NativeQueue<SoeTransferRequest> m_Queue;
        private long m_PendingAmount;
        private decimal m_QueuedTotal;
        private SoeTransferRequest.Dir m_PendingDir;
        private bool m_HasPending;
        private int m_GuardTicks;

        /// <summary>连续多少帧没有进展就放弃本笔（防止死循环占帧）。</summary>
        private const int MaxGuardTicks = 300;

        /// <summary>最近一次被中途放弃的原因（UI 只读；成功完成一笔后清空）。</summary>
        public string LastNotice { get; private set; }

        /// <summary>
        /// 放弃当前这笔转账：留一条 UI 可见的说明，并记一条「已取消」流水，
        /// 避免队列被静默清空、玩家以为钱转过去了。
        /// </summary>
        private void CancelWithNotice(Entity city, string notice)
        {
            LastNotice = notice;
            Mod.Log?.Warn("[SOE] " + notice);
            m_HasPending = false;
            m_PendingAmount = 0L;
            m_GuardTicks = 0;

            EntityManager em = EntityManager;
            if (em.Exists(city) && em.HasComponent<SoeTreasury>(city))
            {
                SoeTreasury treasury = em.GetComponentData<SoeTreasury>(city);
                SoeLedger.Append(em, city, SoeLedgerEntry.KindTransferCancelled,
                    SoeLedgerEntry.ScopeTreasury, Entity.Null, 0L, treasury.m_Balance);
            }
        }

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_CitySystem = World.GetOrCreateSystemManaged<CitySystem>();
            m_Queue = new NativeQueue<SoeTransferRequest>(Allocator.Persistent);
        }

        [Preserve]
        protected override void OnDestroy()
        {
            if (m_Queue.IsCreated) m_Queue.Dispose();
            base.OnDestroy();
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            CancelPending();
        }

        /// <summary>供 UI 调用：提交一笔互换请求（金额自动拆批）。</summary>
        public void RequestTransfer(SoeTransferRequest.Dir dir, long amount)
        {
            if (amount <= 0L) return;
            m_Queue.Enqueue(new SoeTransferRequest { m_Direction = dir, m_Remaining = amount });
            m_QueuedTotal += amount;
        }

        public bool HasPending => m_HasPending || (m_Queue.IsCreated && m_Queue.Count > 0);
        public decimal PendingRemaining => m_PendingAmount + m_QueuedTotal;

        /// <summary>取消当前排队，已转部分不回滚（两边账面始终同步）。</summary>
        public void CancelPending()
        {
            while (m_Queue.IsCreated && m_Queue.Count > 0) m_Queue.TryDequeue(out _);
            m_HasPending = false;
            m_PendingAmount = 0L;
            m_QueuedTotal = 0m;
            m_GuardTicks = 0;
        }

        [Preserve]
        protected override void OnUpdate()
        {
            Entity city = m_CitySystem.City;
            if (city == Entity.Null) return;

            EntityManager em = EntityManager;
            if (!em.HasComponent<SoeTreasury>(city)) return;
            if (!em.HasComponent<PlayerMoney>(city)) return;

            if (!m_HasPending && m_Queue.Count > 0)
            {
                if (m_Queue.TryDequeue(out SoeTransferRequest req))
                {
                    m_PendingDir = req.m_Direction;
                    m_PendingAmount = req.m_Remaining;
                    m_QueuedTotal -= req.m_Remaining;
                    m_HasPending = true;
                    m_GuardTicks = 0;
                }
            }

            if (!m_HasPending || m_PendingAmount <= 0L) return;

            PlayerMoney money = em.GetComponentData<PlayerMoney>(city);

            // 无限资金模式：读数不可信，拒绝互换
            if (money.m_Unlimited)
            {
                CancelPending();
                CancelWithNotice(city, "transfer refused: city runs in unlimited money mode");
                return;
            }

            long step = TransferMath.StepAmount(m_PendingAmount, 0);
            if (step <= 0L) { CancelWithNotice(city, "transfer stopped: nothing left to move"); return; }

            if (m_PendingDir == SoeTransferRequest.Dir.Deposit)
            {
                step = TransferMath.ClampDeposit(step, money.money);
                if (step <= 0L) { CancelWithNotice(city, "deposit stopped: city money is empty"); return; }

                SoeTreasury treasury = em.GetComponentData<SoeTreasury>(city);
                if (TransferMath.WouldOverflow(treasury.m_Balance, step))
                {
                    CancelWithNotice(city, "deposit refused: treasury is full");
                    return;
                }

                long before = money.money;
                money.Subtract((int)step);
                em.SetComponentData(city, money);

                long afterMoney = em.GetComponentData<PlayerMoney>(city).money;
                long actual = before - afterMoney;
                if (actual != step)
                {
                    // 回读的是本模组刚写入的同一份组件，单线程下正常应恒等。
                    // 出现差额说明本帧内还有别的系统改写过 PlayerMoney（例如排队中的经济结算），
                    // 此时以实际扣减量为准记账，避免国库多记。
                    Mod.Log?.Warn($"[SOE] deposit delta mismatch: expected={step} actual={actual}");
                    if (actual <= 0L)
                    {
                        // 一分没进去：累计无进展帧数，超过上限就带说明放弃本笔
                        if (++m_GuardTicks > MaxGuardTicks)
                        {
                            CancelWithNotice(city, "deposit cancelled: city money did not move");
                        }
                        return;
                    }
                    step = actual;
                }

                SoeTreasury fresh = em.GetComponentData<SoeTreasury>(city);
                fresh.m_Balance += step;
                fresh.m_LifetimeExchangeIn = SafeAdd(fresh.m_LifetimeExchangeIn, step);
                em.SetComponentData(city, fresh);

                SoeLedger.Append(em, city, SoeLedgerEntry.KindDeposit,
                    SoeLedgerEntry.ScopeTreasury, Entity.Null, step, fresh.m_Balance);
            }
            else
            {
                SoeTreasury treasury = em.GetComponentData<SoeTreasury>(city);
                step = TransferMath.ClampWithdraw(step, treasury.m_Balance);
                if (step <= 0L) { CancelWithNotice(city, "withdraw stopped: treasury is empty"); return; }

                long currentCityMoney = money.money;
                long headroom = TransferMath.PlayerMoneyCap - currentCityMoney;
                if (headroom <= 0L)
                {
                    CancelWithNotice(city, $"withdraw stopped: city money already at cap ({currentCityMoney})");
                    return;
                }
                if (step > headroom) step = headroom;

                long before = currentCityMoney;
                money.Add((int)step);
                em.SetComponentData(city, money);

                long afterMoney = em.GetComponentData<PlayerMoney>(city).money;
                long actual = afterMoney - before;
                if (actual <= 0L)
                {
                    if (++m_GuardTicks > MaxGuardTicks)
                    {
                        CancelWithNotice(city, "withdraw cancelled: city money did not move");
                    }
                    return;
                }
                if (actual != step) step = actual;

                SoeTreasury fresh = em.GetComponentData<SoeTreasury>(city);
                fresh.m_Balance -= step;
                fresh.m_LifetimeExchangeOut = SafeAdd(fresh.m_LifetimeExchangeOut, step);
                em.SetComponentData(city, fresh);

                SoeLedger.Append(em, city, SoeLedgerEntry.KindWithdraw,
                    SoeLedgerEntry.ScopeTreasury, Entity.Null, -step, fresh.m_Balance);

                if (afterMoney >= TransferMath.PlayerMoneyCap)
                {
                    LastNotice = "withdraw completed early: city money reached the cap";
                    Mod.Log?.Info($"[SOE] withdraw completed early: city money reached cap ({afterMoney})");
                    m_GuardTicks = 0;
                    m_HasPending = false;
                    m_PendingAmount = 0L;
                    return;
                }
            }

            m_GuardTicks = 0;
            m_PendingAmount -= step;
            if (m_PendingAmount <= 0L)
            {
                LastNotice = null;
                m_HasPending = false;
                m_PendingAmount = 0L;
            }
        }

        private static long SafeAdd(long a, long b)
        {
            return TransferMath.TryAdd(a, b, out long r) ? r : long.MaxValue;
        }
    }
}
