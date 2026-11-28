using System;
using Game.Buildings;
using Unity.Entities;

namespace StateOwnedEnterprise.Systems
{
    /// <summary>
    /// 「效率 +15%」政策的唯一持有者。
    ///
    /// 采用模组私有 EfficiencyFactor 值（200，原版只用到 0..31），而不是复用
    /// 原版 <see cref="EfficiencyFactor.GateBypass"/>：
    /// BuildingUtils.SetEfficiencyFactor 会原地覆写同 factor 的条目，复用原版因子
    /// 等于直接改坏 / 删除其它系统（含其它模组）写的效率修正，且不可逆。
    ///
    /// 私有因子的兼容性已用 Cecil 对 Game.dll 逐条核对：
    /// - BuildingUtils.GetEfficiency(DynamicBuffer) 遍历全部条目相乘，不看 m_Factor，
    ///   因此私有因子会正常计入总效率；
    /// - GetEfficiencyFactor / SetEfficiencyFactor 均为线性查找 + 找不到就返回 / 不做，
    ///   不会按因子值取下标；
    /// - 仅 GetEfficiencyFactors(DynamicBuffer, Span) / SetEfficiencyFactors 按
    ///   (int)m_Factor 写 Span（vanilla 内部为 stackalloc 32），调用方只有
    ///   EmergencyShelterAISystem / HospitalAISystem / PowerPlantAISystem /
    ///   WaterPumpingStationAISystem —— 全部运行在服务建筑上，而本模组的效率修正
    ///   只加在企业建筑（工业 / 商业 / 办公）上，两者不会重叠。
    /// </summary>
    internal static class SoeEfficiency
    {
        /// <summary>政策带来的效率乘数。</summary>
        public const float PolicyBoost = 1.15f;

        /// <summary>模组私有因子，原版 EfficiencyFactor 只取 0..31（Count = 32）。</summary>
        public const EfficiencyFactor PolicyFactor = (EfficiencyFactor)200;

        /// <summary>v0.2.1 曾直接占用 GateBypass 并写入 1.15，用于识别需要迁移的旧条目。</summary>
        private const float LegacyBoost = 1.15f;

        private const float Epsilon = 0.001f;

        /// <summary>建筑上是否已带本模组的效率修正。</summary>
        public static bool HasPolicy(EntityManager em, Entity building)
        {
            if (!em.HasBuffer<Efficiency>(building)) return false;
            DynamicBuffer<Efficiency> buf = em.GetBuffer<Efficiency>(building, true);
            for (int i = 0; i < buf.Length; i++)
            {
                if (buf[i].m_Factor == PolicyFactor) return true;
            }
            return false;
        }

        /// <summary>加上（或刷新）效率修正；幂等，可每帧调用。</summary>
        public static void Apply(EntityManager em, Entity building)
        {
            if (!em.HasBuffer<Efficiency>(building)) return;
            DynamicBuffer<Efficiency> buf = em.GetBuffer<Efficiency>(building, true);

            int legacy = -1;
            for (int i = 0; i < buf.Length; i++)
            {
                if (buf[i].m_Factor == PolicyFactor)
                {
                    if (Math.Abs(buf[i].m_Efficiency - PolicyBoost) > Epsilon)
                    {
                        buf[i] = new Efficiency(PolicyFactor, PolicyBoost);
                    }
                    return;
                }

                // v0.2.1 存档：本模组曾把 GateBypass 覆写成 1.15，这里认领为自己的条目，
                // 以免旧存档留下永远无法移除的 GateBypass 修正。
                if (legacy < 0 && buf[i].m_Factor == EfficiencyFactor.GateBypass
                    && Math.Abs(buf[i].m_Efficiency - LegacyBoost) <= Epsilon)
                {
                    legacy = i;
                }
            }

            if (legacy >= 0)
            {
                buf[legacy] = new Efficiency(PolicyFactor, PolicyBoost);
                return;
            }

            buf.Add(new Efficiency(PolicyFactor, PolicyBoost));
        }

        /// <summary>移除本模组的效率修正，只动自己的条目。</summary>
        public static void Remove(EntityManager em, Entity building)
        {
            if (!em.HasBuffer<Efficiency>(building)) return;
            DynamicBuffer<Efficiency> buf = em.GetBuffer<Efficiency>(building, true);
            for (int i = buf.Length - 1; i >= 0; i--)
            {
                EfficiencyFactor factor = buf[i].m_Factor;
                if (factor == PolicyFactor
                    || (factor == EfficiencyFactor.GateBypass && Math.Abs(buf[i].m_Efficiency - LegacyBoost) <= Epsilon))
                {
                    buf.RemoveAtSwapBack(i);
                }
            }
        }
    }
}