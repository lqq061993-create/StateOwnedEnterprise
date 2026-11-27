using System;
using Colossal.IO.AssetDatabase;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.SceneFlow;
using StateOwnedEnterprise.Systems;

namespace StateOwnedEnterprise
{
    public sealed class Mod : IMod
    {
        public const string ModName = "StateOwnedEnterprise";
        public const string ModVersion = "0.1.0";

        /// <summary>本机核实过的目标构建（D:\steam\...\Managed\Game.dll）。</summary>
        public const string TargetGameVersion = "1.6.4f1";
        public const string TargetGameMvid = "46198354D4F94D23BF327E3C085D8B92";

        public static ILog Log { get; private set; }
        public static Settings Settings { get; private set; }

        public void OnLoad(UpdateSystem updateSystem)
        {
            Log = LogManager.GetLogger(ModName);
            Log.SetShowsErrorsInUI(true);

            Settings = new Settings(this);
            AssetDatabase.global.LoadSettings(ModName, Settings, new Settings(this));
            Settings.RegisterInOptionsUI();
            Localization.Register(Settings);

            Log.Info($"[SOE] loading {ModVersion} (target {TargetGameVersion} / {TargetGameMvid})");

            Compatibility.Initialize();
            if (!Compatibility.CanRun)
            {
                Log.Warn("[SOE] compatibility gate closed; systems not installed");
                return;
            }

            // 系统安装顺序：Init → Cleanup → Economy → Transfer → Conversion → UI
            updateSystem.UpdateAt<SoeTreasuryInitSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<SoeCleanupSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<SoeEconomySystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<SoeTransferSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<SoeConversionSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<SoeSelectedInfoSection>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAt<SoeUISystem>(SystemUpdatePhase.UIUpdate);

            if (Settings.DetectConflicts)
            {
                ModConflictDetector.Report();
            }
        }

        public void OnDispose()
        {
            Settings?.UnregisterInOptionsUI();
            Settings = null;
            Log?.Info("[SOE] disposed");
        }
    }
}
