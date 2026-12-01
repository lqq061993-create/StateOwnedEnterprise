using System.Collections.Generic;
using Colossal;
using Colossal.Localization;
using Game.SceneFlow;

namespace StateOwnedEnterprise
{
    public enum SoeLocaleLang
    {
        En,
        ZhHans,
        ZhHant,
    }

    /// <summary>
    /// 三语本地化（en-US / zh-HANS / zh-HANT）。键前缀 SOE: 与 Options.*。
    /// </summary>
    public sealed class SoeLocaleSource : IDictionarySource
    {
        private readonly SoeLocaleLang m_Lang;
        private readonly Settings m_Settings;

        public SoeLocaleSource(SoeLocaleLang lang, Settings settings)
        {
            m_Lang = lang;
            m_Settings = settings;
        }

        public IEnumerable<KeyValuePair<string, string>> ReadEntries(
            IList<IDictionaryEntryError> errors,
            Dictionary<string, int> indexCounts)
        {
            var list = new List<KeyValuePair<string, string>>(Entries.Length + 24);
            for (int i = 0; i < Entries.Length; i++)
            {
                list.Add(new KeyValuePair<string, string>(Entries[i].Key, Pick(Entries[i])));
            }

            if (m_Settings != null)
            {
                AddSettingEntry(list, m_Settings.GetSettingsLocaleID(),
                    "State-Owned Enterprise", "国有企业", "國營企業");

                AddSettingEntry(list, m_Settings.GetOptionGroupLocaleID("soe_general"),
                    "General", "常规设置", "一般設定");
                AddSettingEntry(list, m_Settings.GetOptionGroupLocaleID("soe_advanced"),
                    "Advanced", "高级设置", "進階設定");

                AddSettingOption(list, nameof(Settings.DefaultDividendRate),
                    "Default dividend rate", "默认利润上缴比例", "預設利潤上繳比例",
                    "Default share of monthly profit remitted by newly nationalized enterprises (0-100%).",
                    "新转为国企的企业每月盈利默认上缴比例（0-100%）。",
                    "新轉為國營的企業每月盈餘預設上繳比例（0-100%）。");

                AddSettingOption(list, nameof(Settings.DefaultWageMultiplierPercent),
                    "Target ledger wage multiplier", "账面工资目标倍率", "帳面工資目標倍率",
                    "Initial wage indicator for new enterprises. The ledger moves it toward this value during profitable periods.",
                    "新国企的工资指标初始值，盈利后逐步恢复至此值。",
                    "新國營企業的工資指標初始值，盈餘後逐步恢復至此值。");

                AddSettingOption(list, nameof(Settings.AutoRemit),
                    "Auto remit to treasury", "自动上缴国库", "自動上繳國庫",
                    "When enabled, SOE remittances enter the treasury automatically; when off, they wait in the pending pool.",
                    "开启后国企分红直接入国库；关闭时先进入待上缴池，需手动确认。",
                    "開啟後國營企業盈餘直接進入國庫；關閉時先進入待上繳池，需手動確認。");

                AddSettingOption(list, nameof(Settings.AutoSubsidy),
                    "Auto cover losses", "自动补亏", "自動補虧",
                    "Automatically cover SOE net losses from the treasury balance.",
                    "开启后企业亏损时自动从国库拨付补贴冲抵。",
                    "開啟後企業虧損時自動從國庫撥付補貼沖抵。");

                AddSettingOption(list, nameof(Settings.LossToleranceDays),
                    "Loss tolerance (periods)", "亏损容忍期（周期）", "虧損容忍期（週期）",
                    "Consecutive loss periods tolerated before triggering an alert state.",
                    "连续亏损超过该周期数后将触发告警状态（不强制关停）。",
                    "連續虧損超過此週期數後將觸發警示狀態（不強制關閉）。");

                AddSettingOption(list, nameof(Settings.EnablePanelHotkey),
                    "Enable panel hotkey (Alt+E)", "启用面板快捷键（Alt+E）", "啟用面板快速鍵（Alt+E）",
                    "Toggle the State-Owned Enterprise panel with Alt+E when no text input is focused.",
                    "未聚焦文本输入框时，可使用 Alt+E 快速打开或关闭国企面板。",
                    "未聚焦文字輸入框時，可使用 Alt+E 快速開啟或關閉國營企業面板。");

                AddSettingOption(list, nameof(Settings.DetectConflicts),
                    "Detect overlapping mods", "启动时检测重叠模组", "啟動時偵測重疊模組",
                    "Log warnings at startup if mods that modify company income statistics are loaded.",
                    "启动时检测是否同时加载了改写企业收入统计的重叠模组并输出警告。",
                    "啟動時偵測是否同時載入了改寫企業收入統計的重疊模組並輸出警告。");

                AddSettingOption(list, nameof(Settings.ResetToSafeDefaults),
                    "Reset to safe defaults", "恢复默认设置", "重設為預設值",
                    "Restore all State-Owned Enterprise settings to their recommended default values.",
                    "将国有企业模组的所有设置恢复为推荐默认值。",
                    "將國營企業模組的所有設定重設為建議預設值。");
            }

            return list;
        }

        public void Unload()
        {
        }

        private string Pick((string Key, string En, string ZhHans, string ZhHant) entry)
        {
            switch (m_Lang)
            {
                case SoeLocaleLang.ZhHans: return entry.ZhHans;
                case SoeLocaleLang.ZhHant: return entry.ZhHant;
                default: return entry.En;
            }
        }

        private string Pick(string en, string zhHans, string zhHant)
        {
            switch (m_Lang)
            {
                case SoeLocaleLang.ZhHans: return zhHans;
                case SoeLocaleLang.ZhHant: return zhHant;
                default: return en;
            }
        }

        private void AddSettingEntry(
            List<KeyValuePair<string, string>> list,
            string key,
            string en,
            string zhHans,
            string zhHant)
        {
            if (!string.IsNullOrEmpty(key))
            {
                list.Add(new KeyValuePair<string, string>(key, Pick(en, zhHans, zhHant)));
            }
        }

        private void AddSettingOption(
            List<KeyValuePair<string, string>> list,
            string optionName,
            string labelEn,
            string labelZhHans,
            string labelZhHant,
            string descEn,
            string descZhHans,
            string descZhHant)
        {
            AddSettingEntry(list, m_Settings.GetOptionLabelLocaleID(optionName), labelEn, labelZhHans, labelZhHant);
            AddSettingEntry(list, m_Settings.GetOptionDescLocaleID(optionName), descEn, descZhHans, descZhHant);
        }

        private static readonly (string Key, string En, string ZhHans, string ZhHant)[] Entries =
        {
            ("SOE:PANEL_TITLE",        "State-Owned Enterprises",         "国有企业",                         "國營企業"),
            ("SOE:FAB_LABEL",          "SOE",                             "国企",                             "國企"),
            ("SOE:TAB_TREASURY",       "Treasury",                        "国库",                             "國庫"),
            ("SOE:TAB_COMPANIES",      "Enterprises",                     "国企",                             "國企"),
            ("SOE:TAB_POLICIES",       "Policies",                        "政策",                             "政策"),
            ("SOE:TAB_REPORT",         "Report",                          "报表",                             "報表"),
            ("SOE:TREASURY_BALANCE",   "Treasury balance",                "国库余额",                         "國庫餘額"),
            ("SOE:CITY_MONEY",         "City funds",                      "城市资金",                         "城市資金"),
            ("SOE:DEPOSIT",            "Deposit",                         "存入",                             "存入"),
            ("SOE:WITHDRAW",           "Withdraw",                        "取出",                             "取出"),
            ("SOE:AMOUNT",             "Amount",                          "金额",                             "金額"),
            ("SOE:INVALID_AMOUNT",     "Enter a whole number from 1 to 9,223,372,036,854,775,807.",
                                       "请输入 1 到 9,223,372,036,854,775,807 之间的整数。",
                                       "請輸入 1 到 9,223,372,036,854,775,807 之間的整數。"),
            ("SOE:ALL",                "All",                             "全部",                             "全部"),
            ("SOE:ALL_CITY",           "All city",                        "全部城市",                         "全部城市"),
            ("SOE:ALL_TREASURY",       "All treasury",                    "全部国库",                         "全部國庫"),
            ("SOE:PENDING",            "Transferring",                    "转账中",                           "轉帳中"),
            ("SOE:REMAINING",          "Remaining",                       "剩余",                             "剩餘"),
            ("SOE:TRANSFER_REMAINING", "Transferring, remaining",         "转账中，剩余",                     "轉帳中，剩餘"),
            ("SOE:CANCEL",             "Cancel",                          "取消",                             "取消"),
            ("SOE:LEDGER",             "Recent activity",                 "最近流水",                         "最近流水"),
            ("SOE:NO_LEDGER",          "No activity yet",                 "暂无流水",                         "暫無流水"),
            ("SOE:SCOPE_TREASURY",     "Treasury",                        "国库",                             "國庫"),
            ("SOE:SCOPE_COMPANY",      "Enterprise",                      "企业",                             "企業"),
            ("SOE:LEDGER_KIND_1",      "Deposit",                         "存入",                             "存入"),
            ("SOE:LEDGER_KIND_2",      "Withdraw",                        "取出",                             "取出"),
            ("SOE:LEDGER_KIND_3",      "Remit",                           "上缴",                             "上繳"),
            ("SOE:LEDGER_KIND_4",      "Subsidy",                         "补贴",                             "補貼"),
            ("SOE:LEDGER_KIND_5",      "Arrears",                         "欠付",                             "欠付"),
            ("SOE:LEDGER_KIND_6",      "Cover loss",                      "补亏",                             "補虧"),
            ("SOE:LEDGER_KIND_7",      "Wage delta",                      "工资补差",                         "工資補差"),
            ("SOE:LEDGER_KIND_8",      "Nationalize",                     "转为国企",                         "轉為國企"),
            ("SOE:LEDGER_KIND_9",      "Cleanup",                         "清理并回",                         "清理併回"),
            ("SOE:LEDGER_KIND_10",     "Privatize",                       "转回私营",                         "轉回私營"),
            ("SOE:LEDGER_KIND_11",     "Company -> SOE",                  "公司转入国企",                     "公司轉入國企"),
            ("SOE:LEDGER_KIND_12",     "SOE -> Company",                  "国企拨付公司",                     "國企撥付公司"),
            ("SOE:LEDGER_KIND_13",     "Treasury -> SOE",                 "国库注资国企",                     "國庫注資國企"),
            ("SOE:LEDGER_KIND_14",     "SOE -> Treasury",                 "国企提取入库",                     "國企提取入庫"),
            ("SOE:LEDGER_KIND_15",     "Transfer cancelled",              "转账已取消",                       "轉帳已取消"),
            ("SOE:CONVERT",            "Nationalize",                     "转为国企",                         "轉為國企"),
            ("SOE:REVERT",             "Privatize",                       "转回私营",                         "轉回私營"),
            ("SOE:AUTO_REMIT",         "Auto remit (off by default)",     "自动上缴（默认关闭）",             "自動上繳（預設關閉）"),
            ("SOE:AUTO_SUBSIDY",       "Auto subsidy",                    "自动补亏",                         "自動補虧"),
            ("SOE:DIVIDEND_RATE",      "Dividend rate",                   "上缴比例",                         "上繳比例"),
            ("SOE:WAGE_MULTIPLIER",    "Ledger wage multiplier",          "账面工资倍率",                     "帳面工資倍率"),
            ("SOE:PROD_INTENSITY",     "Ledger production intensity",     "账面生产强度",                     "帳面生產強度"),
            ("SOE:LOSS_ALERT",         "prolonged loss",                  "持续亏损",                         "持續虧損"),
            ("SOE:LOSS_TOLERANCE",     "Loss tolerance (days)",           "亏损容忍期（天）",                 "虧損容忍期（天）"),
            ("SOE:RESERVE_HINT",       "One month of operating funds is locked", "1 个月运营资金已锁定",            "1 個月營運資金已鎖定"),
            ("SOE:ARREARS",            "Arrears",                         "欠付",                             "欠付"),
            ("SOE:LIFETIME_REMITTED",  "Total remitted",                  "累计上缴",                         "累計上繳"),
            ("SOE:LIFETIME_SUBSIDY",   "Total subsidy",                   "累计补贴",                         "累計補貼"),
            ("SOE:LIFETIME_IN",        "Total deposited",                 "累计存入",                         "累計存入"),
            ("SOE:LIFETIME_OUT",       "Total withdrawn",                 "累计取出",                         "累計取出"),
            ("SOE:TOTAL_ASSETS",       "Total enterprise assets",         "国企总资产",                       "國企總資產"),
            ("SOE:COMPANY_COUNT",      "Enterprise count",                "国企数量",                         "國企數量"),
            ("SOE:IRON_RICE_BOWL",     "Job guarantee flag",              "岗位保障标记",                     "職位保障標記"),
            ("SOE:UNLIMITED_REFUSED",  "Unlimited money: transfers off",  "无限资金模式：互换已禁用",         "無限資金模式：互換已停用"),
            ("SOE:TRANSFER_NOTICE",    "Transfer notice",                 "转账提示",                         "轉帳提示"),
            ("SOE:EMPTY_STATE",        "No state-owned enterprises yet. Select an operating building to nationalize it.",
                                       "还没有国有企业。选中一栋经营性建筑后可从建筑面板或上方卡片转换。",
                                       "尚未有國營企業。選取一棟經營性建築後，可從建築面板或上方卡片轉換。"),
            ("SOE:CONFIRM_REMIT",      "Move pending remit to treasury",  "把待上缴额转入国库",               "將待上繳額轉入國庫"),
            ("SOE:PENDING_REMIT_LABEL","Pending remit",                   "待上缴",                           "待上繳"),
            ("SOE:CONFIRM_REMIT_BTN",  "Move to treasury",                "转入国库",                         "轉入國庫"),
            ("SOE:SELECTED_CARD_TITLE","Selected building",               "当前选中建筑",                     "目前選取建築"),
            ("SOE:SELECTED_NONE",      "Select an operating building on the map to nationalize or manage it.",
                                       "在地图上选中一栋经营性建筑后可在此转换或管理。",
                                       "在地圖上選取一棟經營性建築後，可在此轉換或管理。"),
            ("SOE:STATUS_SOE",         "State-Owned Enterprise",          "国有企业",                         "國營企業"),
            ("SOE:STATUS_PRIVATE",     "Private operating company",       "私营经营企业",                     "私營經營企業"),
            ("SOE:BUILDING_PREFIX",    "Building #",                      "建筑 #",                           "建築 #"),
            ("SOE:STATUS_NORMAL",      "Healthy",                         "运转正常",                         "運作正常"),
            ("SOE:BALANCE_RESERVE",    "Balance / 1-month reserve",        "余额 / 1 个月准备金",              "餘額 / 1 個月準備金"),
            ("SOE:ACCOUNT_BALANCE",    "Account balance",                 "账户余额",                         "帳戶餘額"),
            ("SOE:RESERVE_30D",        "1-month reserve",                 "1 个月准备金",                     "1 個月準備金"),
            ("SOE:ACCOUNTING_NOTE",    "Ledger figures (not cash in game)", "账面数值（非游戏内现金）",         "帳面數值（非遊戲內現金）"),
            ("SOE:LAST_PROFIT",        "Last profit/loss",                "上期盈亏",                         "上期盈虧"),
            ("SOE:DAYS_IN_LOSS",       "Loss streak",                     "连续亏损",                         "連續虧損"),
            ("SOE:PERIOD_UNIT",        "periods",                         "期",                               "期"),
            ("SOE:SPECIAL_CLAUSE",     "Special policy",                  "特殊条款",                         "特殊條款"),
            ("SOE:REPORT_NOTE",        "Note: Reports track cumulative totals from v0.1.",
                                       "注：自 0.1 起报表为累计口径。",
                                       "註：自 0.1 起報表為累計口徑。"),
            ("SOE:SECTION_TITLE",      "State-Owned Enterprise",          "国有企业",                         "國營企業"),
            ("SOE:COMPANY_CASH",       "Company cash",                    "公司资金",                         "公司資金"),
            ("SOE:COMPANY_TO_SOE",     "Move to SOE",                     "转入国企",                         "轉入國企"),
            ("SOE:SOE_TO_COMPANY",     "Move to company",                 "转给公司",                         "轉給公司"),
            ("SOE:ALL_TO_SOE",         "All -> SOE",                      "全转国企",                         "全轉國企"),
            ("SOE:ALL_TO_COMPANY",     "All -> Company",                  "全转公司",                         "全轉公司"),
            ("SOE:ACCOUNT_TRANSFER_AMT","Transfer amount",                "互转金额",                         "互轉金額"),
            ("SOE:TOPLEFT_TOOLTIP",    "State-Owned Enterprises (Alt+E)", "国有企业国库与管理面板 (Alt+E)",   "國營企業國庫與管理面板 (Alt+E)"),
            ("SOE:TREASURY_TO_SOE",    "Inject from treasury",            "国库注资",                         "國庫注資"),
            ("SOE:SOE_TO_TREASURY",    "Extract to treasury",             "提回国库",                         "提回歸庫"),
            ("SOE:PAIR_TREASURY_SOE",  "Treasury <-> SOE",                "国库 ↔ 国企",                     "國庫 ↔ 國企"),
            ("SOE:PAIR_SOE_COMPANY",   "SOE <-> Company",                 "国企 ↔ 公司",                     "國企 ↔ 公司"),
            ("SOE:WORKERS_LABEL",      "Employees (protected)",           "在职员工 / 编制",                  "在職員工 / 編制"),
            ("SOE:PROTECTED_BADGE",    "No-Layoff Protected",             "铁饭碗受保",                       "鐵飯碗受保"),
            ("SOE:CUSTOM_WORKERS",     "Custom headcount (1-500)",        "自定义编制 (1-500)",               "自訂編制 (1-500)"),
            ("SOE:APPLY_WORKERS",      "Apply",                           "应用编制",                         "套用編制"),
            ("SOE:RESET_WORKERS",      "Auto",                            "跟随原版",                         "跟隨原版"),
            ("SOE:KPI_PROTECTED",      "SOE workers",                     "国企受保员工",                     "國企受保員工"),
            ("SOE:KPI_UNEMPLOYED",     "Unemployed pool",                 "待雇失业人口",                     "待僱失業人口"),
            ("SOE:POLICY_SECTION",     "Citywide SOE Policies",           "全城国企专用政策",                 "全城國營企業專用政策"),
            ("SOE:POLICY_MIN_WAGE_HDR","Minimum Monthly Wage Floor",      "国企最低月薪标准",                 "國企最低月薪標準"),
            ("SOE:POLICY_MIN_WAGE_DESC","Top up every SOE employee's household income when vanilla wage is below this floor.",
                                       "当员工原版月薪低于此标准时，每期结算自动从国企/国库补差发放到员工家庭资金。",
                                       "當員工原版月薪低於此標準時，每期結算自動由國企/國庫補差發放至員工家庭資金。"),
            ("SOE:POLICY_1_TITLE",     "Iron Rice Bowl Protection",       "铁饭碗全员保障",                   "鐵飯碗全員保障"),
            ("SOE:POLICY_1_DESC",      "Forbid firing SOE workers unless deceased or privatized, block MovingAway, and freeze wage cuts.",
                                       "严禁开除在职国企员工（除非自然死亡或转为私企），阻止原版破产清退并冻结亏损降薪。",
                                       "嚴禁開除在職國企員工（除非自然死亡或轉為私企），阻止原版破產清退並凍結虧損降薪。"),
            ("SOE:POLICY_2_TITLE",     "Unemployed Hiring Guarantee",     "失业人口托底雇佣",                 "失業人口托底僱用"),
            ("SOE:POLICY_2_DESC",      "Automatically recruit eligible local unemployed citizens to fill open SOE headcount.",
                                       "国企有空余编制时自动从全城吸纳符合条件的本地失业人口入职并纳入铁饭碗保障。",
                                       "國企有空餘編制時自動從全城吸納符合條件的本地失業人口入職並納入鐵飯碗保障。"),
            ("SOE:POLICY_3_TITLE",     "Minimum Wage Guarantee",          "最低薪资托底发放",                 "最低薪資托底發放"),
            ("SOE:POLICY_3_DESC",      "Pay real cash wage top-ups directly to employee households whenever vanilla wages fall short.",
                                       "按下方最低月薪标准核算原版薪资差额，真实发放到员工所属家庭钱包并计入工资补差流水。",
                                       "按下方最低月薪標準核算原版薪資差額，真實發放至員工所屬家庭錢包並計入工資補差流水。"),
            ("SOE:POLICY_4_TITLE",     "Efficiency Incentive Plan",       "稳产增效激励计划",                 "穩產增效激勵計畫"),
            ("SOE:POLICY_4_DESC",      "Grant +15% building Efficiency to all SOEs; deduct 5% of positive profit as incentive cost.",
                                       "为全部国企建筑提供 +15% 原版生产/服务效率加成，结算时扣除 5% 正利润作为激励基金。",
                                       "為全部國企建築提供 +15% 原版生產/服務效率加成，結算時扣除 5% 正利潤作為激勵基金。"),
            ("SOE:POLICY_5_TITLE",     "Livelihood Price Concession",     "民生保供让利政策",                 "民生保供讓利政策"),
            ("SOE:POLICY_5_DESC",      "Lower effective SOE dividend remittance rate by 20 percentage points to retain working capital.",
                                       "将国企实际利润上缴比例下调 20 个百分点（最低 0%），把更多盈余留存企业发展。",
                                       "將國企實際利潤上繳比例下調 20 個百分點（最低 0%），把更多盈餘留存企業發展。"),
            ("SOE:POLICY_6_TITLE",     "Treasury Cashflow Bailout",       "国库运营现金纾困",                 "國庫營運現金紓困"),
            ("SOE:POLICY_6_DESC",      "Auto-top-up company cash to 50% of monthly operating cost from SOE/treasury balance at settlement.",
                                       "结算时若公司原版现金不足月运营成本的 50%，自动从国企账户或国库补足现金防断链。",
                                       "結算時若公司原版現金不足月營運成本的 50%，自動從國企帳戶或國庫補足現金防斷鏈。"),
        };
    }

    public static class Localization
    {
        public static void Register(Settings settings)
        {
            LocalizationManager manager = GameManager.instance?.localizationManager;
            if (manager == null) return;

            TryAdd(manager, "en-US", new SoeLocaleSource(SoeLocaleLang.En, settings));
            TryAdd(manager, "zh-HANS", new SoeLocaleSource(SoeLocaleLang.ZhHans, settings));
            TryAdd(manager, "zh-HANT", new SoeLocaleSource(SoeLocaleLang.ZhHant, settings));
        }

        private static void TryAdd(LocalizationManager manager, string localeId, IDictionarySource source)
        {
            try
            {
                manager.AddSource(localeId, source);
            }
            catch (System.Exception ex)
            {
                // 本地化失败不影响模组运行，但要留下痕迹：否则界面上只会静默显示键名
                Mod.Log?.Warn($"[SOE] localization source '{localeId}' rejected: {ex.GetType().Name}: {ex.Message}");
            }
        }
    }
}
