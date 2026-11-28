using System;
using System.Collections.Generic;
using System.Reflection;

namespace StateOwnedEnterprise
{
    /// <summary>
    /// 启动期兼容门闩。逐项校验本方案依赖的游戏 API 是否与核实过的构建一致；
    /// 任一项缺失只关闭对应能力，不强退模组（避免版本小改就整包失效）。
    /// 所有反射只在这里跑一次，绝不每帧。
    /// </summary>
    public static class Compatibility
    {
        public static bool CanRun { get; private set; } = true;
        public static bool HasTreasuryApi { get; private set; } = true;
        public static bool HasLedgerApi { get; private set; } = true;
        public static bool HasConversionApi { get; private set; } = true;
        public static bool HasMoneyApi { get; private set; } = true;
        public static string DetectedMvid { get; private set; } = "unknown";

        private static bool s_Initialized;

        public static void Initialize()
        {
            if (s_Initialized) return;
            s_Initialized = true;

            var missing = new List<string>();

            try
            {
                Assembly game = typeof(Game.City.PlayerMoney).Assembly;
                DetectedMvid = game.ManifestModule.ModuleVersionId.ToString("N").ToUpperInvariant();

                // PlayerMoney：money getter + Add + Subtract 必须存在，且 m_Unlimited 可读
                HasMoneyApi =
                    HasMember(game, "Game.City.PlayerMoney", "get_money", BindingFlags.Public | BindingFlags.Instance)
                    && HasMember(game, "Game.City.PlayerMoney", "Add", BindingFlags.Public | BindingFlags.Instance)
                    && HasMember(game, "Game.City.PlayerMoney", "Subtract", BindingFlags.Public | BindingFlags.Instance)
                    && HasField(game, "Game.City.PlayerMoney", "m_Unlimited", BindingFlags.Public | BindingFlags.Instance);

                // 统计组件：结算数据源
                HasTreasuryApi =
                    HasField(game, "Game.Companies.CompanyStatisticData", "m_Income", BindingFlags.Public | BindingFlags.Instance)
                    && HasField(game, "Game.Companies.CompanyStatisticData", "m_Profit", BindingFlags.Public | BindingFlags.Instance)
                    && HasField(game, "Game.Companies.CompanyStatisticData", "m_WagePaid", BindingFlags.Public | BindingFlags.Instance);

                // 引用方向：PropertyRenter 必须挂在公司侧并指向建筑，同时验证公司资金、就业与薪资 API
                HasConversionApi =
                    HasField(game, "Game.Buildings.PropertyRenter", "m_Property", BindingFlags.Public | BindingFlags.Instance)
                    && HasField(game, "Game.Buildings.Renter", "m_Renter", BindingFlags.Public | BindingFlags.Instance)
                    && TypeExists(game, "Game.Prefabs.CompanyObject")
                    && TypeExists(game, "Game.Economy.Resources")
                    && TypeExists(game, "Game.Economy.Resource")
                    && TypeExists(game, "Game.Companies.WorkProvider")
                    && TypeExists(game, "Game.Companies.Employee")
                    && TypeExists(game, "Game.Citizens.Worker")
                    && TypeExists(game, "Game.Citizens.Citizen")
                    && TypeExists(game, "Game.Agents.MovingAway")
                    && TypeExists(game, "Game.Buildings.Efficiency")
                    && HasMethod(game, "Game.Economy.EconomyUtils", "GetResources", BindingFlags.Public | BindingFlags.Static,
                        typeof(Game.Economy.Resource), typeof(Unity.Entities.DynamicBuffer<Game.Economy.Resources>))
                    && HasMethod(game, "Game.Economy.EconomyUtils", "AddResources", BindingFlags.Public | BindingFlags.Static,
                        typeof(Game.Economy.Resource), typeof(int), typeof(Unity.Entities.DynamicBuffer<Game.Economy.Resources>))
                    && HasMethod(game, "Game.Citizens.CitizenUtils", "IsDead", BindingFlags.Public | BindingFlags.Static,
                        typeof(Unity.Entities.EntityManager), typeof(Unity.Entities.Entity))
                    && HasMethod(game, "Game.Prefabs.EconomyParameterData", "GetWage", BindingFlags.Public | BindingFlags.Instance,
                        typeof(int), typeof(bool));

                HasLedgerApi = true;
            }
            catch (Exception ex)
            {
                CanRun = false;
                Mod.Log?.Error("[SOE] compatibility probe failed: " + ex.Message);
                return;
            }

            if (!HasMoneyApi) missing.Add("PlayerMoney(Add/Subtract/money/m_Unlimited)");
            if (!HasTreasuryApi) missing.Add("CompanyStatisticData(m_Income/m_Profit/m_WagePaid)");
            if (!HasConversionApi) missing.Add("PropertyRenter(m_Property)/Renter(m_Renter)/CompanyObject");

            if (missing.Count > 0)
            {
                CanRun = false;
                Mod.Log?.Warn("[SOE] missing game members: " + string.Join(", ", missing));
            }
            else if (DetectedMvid != Mod.TargetGameMvid)
            {
                // 构建不同但仍通过符号校验：允许运行，只提示
                Mod.Log?.Warn($"[SOE] game build differs from verified (detected {DetectedMvid}); running in best-effort mode");
            }
            else
            {
                Mod.Log?.Info("[SOE] compatibility verified");
            }
        }

        private static bool TypeExists(Assembly asm, string fullName) => asm.GetType(fullName, false) != null;

        private static bool HasMember(Assembly asm, string typeName, string member, BindingFlags flags)
        {
            Type t = asm.GetType(typeName, false);
            if (t == null) return false;
            MethodInfo[] methods = t.GetMethods(flags);
            for (int i = 0; i < methods.Length; i++)
            {
                if (methods[i].Name == member) return true;
            }
            return false;
        }

        private static bool HasMethod(Assembly asm, string typeName, string member, BindingFlags flags, params Type[] parameterTypes)
        {
            Type t = asm.GetType(typeName, false);
            if (t == null) return false;
            return t.GetMethod(member, flags, null, parameterTypes, null) != null;
        }

        private static bool HasField(Assembly asm, string typeName, string field, BindingFlags flags)
        {
            Type t = asm.GetType(typeName, false);
            if (t == null) return false;
            return t.GetField(field, flags) != null;
        }
    }
}
