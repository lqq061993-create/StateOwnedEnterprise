using System;
using System.Reflection;


namespace StateOwnedEnterprise
{
    /// <summary>
    /// 启动时检测功能重叠的已装模组。
    /// 已知重叠：IndustryMaster 在做「企业收入补发 / 虚空岗位 / 虚空运货」，
    /// 与本模组的企业账户结算面重叠；同装时可能互相改写 CompanyStatisticData，
    /// 导致结算基数漂移。只告警，不强行阻止加载。
    /// </summary>
    public static class ModConflictDetector
    {
        private static readonly string[] s_KnownOverlap = { "IndustryMaster", "PowerGridUnified" };

        public static void Report()
        {
            try
            {
                int found = 0;
                foreach (string name in s_KnownOverlap)
                {
                    if (IsAssemblyLoaded(name))
                    {
                        Mod.Log?.Warn($"[SOE] detected overlapping mod '{name}': company income/statistics may be rewritten externally; ledger drift is expected");
                        found++;
                    }
                }
                if (found == 0)
                {
                    Mod.Log?.Info("[SOE] no known overlapping mods detected");
                }
            }
            catch (Exception ex)
            {
                Mod.Log?.Warn("[SOE] conflict detection skipped: " + ex.Message);
            }
        }

        private static bool IsAssemblyLoaded(string simpleName)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (string.Equals(asm.GetName().Name, simpleName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
