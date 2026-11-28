using Colossal.IO.AssetDatabase;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.Serialization;
using StateOwnedEnterprise.Systems;

namespace StateOwnedEnterprise
{
    public sealed class Mod : IMod
    {
        public const string ModName = "StateOwnedEnterprise";
        public const string ModVersion = "0.2.0";

        /// <summary>已核对的游戏构建。</summary>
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

            updateSystem.UpdateAt<SoeTreasuryInitSystem>(SystemUpdatePhase.GameSimulation);
            // Recover deleted buildings after tool changes and before save or entity cleanup.
            updateSystem.UpdateBefore<SoeCleanupSystem, SaveGameSystem>(SystemUpdatePhase.MainLoop);
            updateSystem.UpdateAt<SoeEmploymentSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<SoeEconomySystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<SoeTransferSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<SoeConversionSystem>(SystemUpdatePhase.GameSimulation);
            // SelectedInfoUISystem drives this section via AddMiddleSection.
            updateSystem.World.GetOrCreateSystemManaged<SoeSelectedInfoSection>();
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
