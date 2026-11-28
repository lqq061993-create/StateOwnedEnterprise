using System;
using Colossal.IO.AssetDatabase;
using Game.Modding;
using Game.Settings;

namespace StateOwnedEnterprise
{
    [FileLocation(Mod.ModName)]
    [SettingsUIGroupOrder("soe_general", "soe_advanced")]
    [SettingsUIShowGroupName("soe_general", "soe_advanced")]
    public sealed class Settings : ModSetting
    {
        public Settings(IMod mod) : base(mod)
        {
            SetDefaults();
        }

        /// <summary>默认上缴比例（0-100）。</summary>
        [SettingsUISlider(min = 0, max = 100, step = 5, unit = Game.UI.Unit.kPercentage)]
        [SettingsUISection("soe_general")]
        public int DefaultDividendRate { get; set; }

        /// <summary>默认工资倍率（50-200%）。</summary>
        [SettingsUISlider(min = 50, max = 200, step = 5, unit = Game.UI.Unit.kPercentage)]
        [SettingsUISection("soe_general")]
        public int DefaultWageMultiplierPercent { get; set; }

        /// <summary>自动上缴：默认关闭（避免凭空注入货币导致通胀）。</summary>
        [SettingsUISection("soe_general")]
        public bool AutoRemit { get; set; }

        /// <summary>自动补亏：默认开启。</summary>
        [SettingsUISection("soe_general")]
        public bool AutoSubsidy { get; set; }

        /// <summary>亏损容忍期（游戏日）。</summary>
        [SettingsUISlider(min = 7, max = 180, step = 1)]
        [SettingsUISection("soe_general")]
        public int LossToleranceDays { get; set; }

        /// <summary>面板快捷键开关（默认 Alt+E）。</summary>
        [SettingsUISection("soe_general")]
        public bool EnablePanelHotkey { get; set; }

        /// <summary>启动时检测功能重叠的已装模组。</summary>
        [SettingsUISection("soe_advanced")]
        public bool DetectConflicts { get; set; }

        public override void SetDefaults()
        {
            DefaultDividendRate = 60;
            DefaultWageMultiplierPercent = 100;
            AutoRemit = false;      // 默认关闭：上缴→互换→城市资金是纯注入，需玩家显式开启
            AutoSubsidy = true;
            LossToleranceDays = 30;
            EnablePanelHotkey = true;
            DetectConflicts = true;
        }

        [SettingsUISection("soe_advanced")]
        [SettingsUIButton]
        public bool ResetToSafeDefaults
        {
            set { SetDefaults(); }
        }
    }
}
