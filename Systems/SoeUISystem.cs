using System;
using System.Globalization;
using System.Text;
using Colossal.Serialization.Entities;
using Colossal.UI.Binding;
using Game;
using Game.Buildings;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.SceneFlow;
using Game.Simulation;
using Game.Tools;
using Game.UI;
using Game.UI.InGame;
using StateOwnedEnterprise.Logic;
using StateOwnedEnterprise.Systems;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.Scripting;

namespace StateOwnedEnterprise
{
    /// <summary>
    /// C# ↔ React 的桥。
    /// 重要稳定性约定：所有 TriggerBinding 回调仅向队列入队，绝不在 Cohtml 原生回调栈内直接做 ECS 结构性修改；
    /// 统一在 OnUpdate()（UIUpdate 阶段）安全冲刷队列，既杜绝原生崩溃，又保证暂停时操作即时生效。
    /// </summary>
    [Preserve]
    public partial class SoeUISystem : UISystemBase
    {
        private const string Group = "soe";
        private const int RefreshIntervalFrames = 15;

        private CitySystem m_CitySystem;
        private SelectedInfoUISystem m_SelectedInfoUISystem;
        private SoeTransferSystem m_TransferSystem;
        private SoeConversionSystem m_ConversionSystem;

        private EntityQuery m_OwnedQuery;
        private EntityQuery m_UnemployedQuery;

        private ValueBinding<string> m_TreasuryBalance;
        private ValueBinding<int> m_CityMoney;
        private ValueBinding<string> m_PendingRemit;
        private ValueBinding<string> m_LifetimeRemitted;
        private ValueBinding<string> m_LifetimeSubsidy;
        private ValueBinding<string> m_LifetimeIn;
        private ValueBinding<string> m_LifetimeOut;
        private ValueBinding<bool> m_AutoRemit;
        private ValueBinding<bool> m_AutoSubsidy;
        private ValueBinding<bool> m_TransferPending;
        private ValueBinding<string> m_TransferRemaining;
        private ValueBinding<bool> m_UnlimitedMoney;
        private ValueBinding<int> m_CompanyCount;
        private ValueBinding<string> m_TotalCompanyAssets;
        private ValueBinding<int> m_TotalProtectedWorkers;
        private ValueBinding<int> m_UnemployedCount;
        private ValueBinding<int> m_PolicyFlags;
        private ValueBinding<int> m_MinWage;
        private ValueBinding<string> m_CompaniesJson;
        private ValueBinding<string> m_LedgerJson;
        private ValueBinding<string> m_SelectedBuildingJson;
        private ValueBinding<bool> m_EnablePanelHotkey;
        private ValueBinding<string> m_ModVersion;
        private ValueBinding<string> m_TransferNotice;

        private int m_LastCompanyCount = -1;
        private int m_LastLedgerCount = -1;
        private int m_RefreshCounter;
        private bool m_ForceRefresh;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_CitySystem = World.GetOrCreateSystemManaged<CitySystem>();
            m_SelectedInfoUISystem = World.GetOrCreateSystemManaged<SelectedInfoUISystem>();
            m_TransferSystem = World.GetOrCreateSystemManaged<SoeTransferSystem>();
            m_ConversionSystem = World.GetOrCreateSystemManaged<SoeConversionSystem>();

            m_OwnedQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<SoeBuildingOwned>(), ComponentType.ReadOnly<Building>() },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
            });
            m_UnemployedQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Citizen>(), ComponentType.ReadOnly<HouseholdMember>() },
                None = new[]
                {
                    ComponentType.ReadOnly<Worker>(),
                    ComponentType.ReadOnly<Game.Citizens.Student>(),
                    ComponentType.ReadOnly<Deleted>(),
                    ComponentType.ReadOnly<Temp>(),
                },
            });

            AddBinding(m_TreasuryBalance = new ValueBinding<string>(Group, "treasuryBalance", "0"));
            AddBinding(m_CityMoney = new ValueBinding<int>(Group, "cityMoney", 0));
            AddBinding(m_PendingRemit = new ValueBinding<string>(Group, "pendingRemit", "0"));
            AddBinding(m_LifetimeRemitted = new ValueBinding<string>(Group, "lifetimeRemitted", "0"));
            AddBinding(m_LifetimeSubsidy = new ValueBinding<string>(Group, "lifetimeSubsidy", "0"));
            AddBinding(m_LifetimeIn = new ValueBinding<string>(Group, "lifetimeIn", "0"));
            AddBinding(m_LifetimeOut = new ValueBinding<string>(Group, "lifetimeOut", "0"));
            AddBinding(m_AutoRemit = new ValueBinding<bool>(Group, "autoRemit", false));
            AddBinding(m_AutoSubsidy = new ValueBinding<bool>(Group, "autoSubsidy", true));
            AddBinding(m_TransferPending = new ValueBinding<bool>(Group, "transferPending", false));
            AddBinding(m_TransferRemaining = new ValueBinding<string>(Group, "transferRemaining", "0"));
            AddBinding(m_UnlimitedMoney = new ValueBinding<bool>(Group, "unlimitedMoney", false));
            AddBinding(m_CompanyCount = new ValueBinding<int>(Group, "companyCount", 0));
            AddBinding(m_TotalCompanyAssets = new ValueBinding<string>(Group, "totalCompanyAssets", "0"));
            AddBinding(m_TotalProtectedWorkers = new ValueBinding<int>(Group, "totalProtectedWorkers", 0));
            AddBinding(m_UnemployedCount = new ValueBinding<int>(Group, "unemployedCount", 0));
            AddBinding(m_PolicyFlags = new ValueBinding<int>(Group, "policyFlags", SoeCityPolicies.CreateDefault().m_PolicyFlags));
            AddBinding(m_MinWage = new ValueBinding<int>(Group, "minWage", SoeCityPolicies.DefaultMinWage));
            AddBinding(m_CompaniesJson = new ValueBinding<string>(Group, "companiesJson", "[]"));
            AddBinding(m_LedgerJson = new ValueBinding<string>(Group, "ledgerJson", "[]"));
            AddBinding(m_SelectedBuildingJson = new ValueBinding<string>(Group, "selectedBuildingJson", "null"));
            AddBinding(m_EnablePanelHotkey = new ValueBinding<bool>(Group, "enablePanelHotkey", true));
            AddBinding(m_ModVersion = new ValueBinding<string>(Group, "modVersion", Mod.ModVersion));
            AddBinding(m_TransferNotice = new ValueBinding<string>(Group, "transferNotice", ""));

            // 触发命令（全部纯入队，零同步 ECS 修改）
            AddBinding(new TriggerBinding<string>(Group, "deposit", amount => RequestTransfer(SoeTransferRequest.Dir.Deposit, amount)));
            AddBinding(new TriggerBinding<string>(Group, "withdraw", amount => RequestTransfer(SoeTransferRequest.Dir.Withdraw, amount)));
            AddBinding(new TriggerBinding(Group, "cancelTransfer", OnCancelTransfer));
            AddBinding(new TriggerBinding<bool>(Group, "setAutoRemit", v => EnqueueTreasuryFlag(SoeTreasury.FlagAutoRemit, v)));
            AddBinding(new TriggerBinding<bool>(Group, "setAutoSubsidy", v => EnqueueTreasuryFlag(SoeTreasury.FlagAutoSubsidy, v)));
            AddBinding(new TriggerBinding<Entity>(Group, "convert", OnConvert));
            AddBinding(new TriggerBinding<Entity>(Group, "revert", OnRevert));
            AddBinding(new TriggerBinding<Entity, string>(Group, "companyToSoe", (entity, amount) => EnqueueCompanyCashTransfer(entity, true, amount)));
            AddBinding(new TriggerBinding<Entity, string>(Group, "soeToCompany", (entity, amount) => EnqueueCompanyCashTransfer(entity, false, amount)));
            AddBinding(new TriggerBinding<Entity, string>(Group, "treasuryToSoe", (entity, amount) => EnqueueTreasurySoeTransfer(entity, true, amount)));
            AddBinding(new TriggerBinding<Entity, string>(Group, "soeToTreasury", (entity, amount) => EnqueueTreasurySoeTransfer(entity, false, amount)));
            AddBinding(new TriggerBinding<Entity, int>(Group, "setCustomMaxWorkers", OnSetCustomMaxWorkers));
            AddBinding(new TriggerBinding<int, bool>(Group, "setPolicyFlag", OnSetPolicyFlag));
            AddBinding(new TriggerBinding<int>(Group, "setMinWage", OnSetMinWage));
            AddBinding(new TriggerBinding(Group, "confirmPendingRemit", OnConfirmPendingRemit));
        }

        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_LastCompanyCount = -1;
            m_LastLedgerCount = -1;
            m_RefreshCounter = 0;
            m_ForceRefresh = false;
            m_TreasuryBalance.Update("0");
            m_CityMoney.Update(0);
            m_PendingRemit.Update("0");
            m_LifetimeRemitted.Update("0");
            m_LifetimeSubsidy.Update("0");
            m_LifetimeIn.Update("0");
            m_LifetimeOut.Update("0");
            m_AutoRemit.Update(false);
            m_AutoSubsidy.Update(true);
            m_TransferPending.Update(false);
            m_TransferRemaining.Update("0");
            m_UnlimitedMoney.Update(false);
            m_CompanyCount.Update(0);
            m_TotalCompanyAssets.Update("0");
            m_TotalProtectedWorkers.Update(0);
            m_UnemployedCount.Update(0);
            m_PolicyFlags.Update(SoeCityPolicies.CreateDefault().m_PolicyFlags);
            m_MinWage.Update(SoeCityPolicies.DefaultMinWage);
            m_CompaniesJson?.Update("[]");
            m_LedgerJson?.Update("[]");
            m_SelectedBuildingJson?.Update("null");
        }

        private void RequestTransfer(SoeTransferRequest.Dir direction, string text)
        {
            if (TransferMath.TryParseAmount(text, out long amount))
            {
                m_TransferSystem?.RequestTransfer(direction, amount);
            }
        }

        private void OnCancelTransfer() => m_TransferSystem?.CancelPending();

        private void OnConvert(Entity entity)
        {
            m_ConversionSystem?.RequestConvert(entity);
            m_ForceRefresh = true;
        }

        private void OnRevert(Entity entity)
        {
            m_ConversionSystem?.RequestRevert(entity);
            m_ForceRefresh = true;
        }

        private void EnqueueCompanyCashTransfer(Entity entity, bool toSoe, string text)
        {
            if (m_ConversionSystem == null || !TransferMath.TryParseAmount(text, out long amount))
                return;
            m_ConversionSystem.RequestCompanyCashTransfer(entity, toSoe, amount);
            m_ForceRefresh = true;
        }

        private void EnqueueTreasurySoeTransfer(Entity entity, bool toSoe, string text)
        {
            if (m_ConversionSystem == null || !TransferMath.TryParseAmount(text, out long amount))
                return;
            m_ConversionSystem.RequestTreasurySoeTransfer(entity, toSoe, amount);
            m_ForceRefresh = true;
        }

        private void OnSetCustomMaxWorkers(Entity entity, int maxWorkers)
        {
            m_ConversionSystem?.RequestSetCustomMaxWorkers(entity, maxWorkers);
            m_ForceRefresh = true;
        }

        private void EnqueueTreasuryFlag(byte flag, bool value)
        {
            m_ConversionSystem?.RequestSetTreasuryFlag(flag, value);
            m_ForceRefresh = true;
        }

        private void OnConfirmPendingRemit()
        {
            m_ConversionSystem?.RequestConfirmPendingRemit();
            m_ForceRefresh = true;
        }

        private void OnSetPolicyFlag(int flag, bool enabled)
        {
            m_ConversionSystem?.RequestSetPolicyFlag(flag, enabled);
            m_ForceRefresh = true;
        }

        private void OnSetMinWage(int minWage)
        {
            m_ConversionSystem?.RequestSetMinWage(minWage);
            m_ForceRefresh = true;
        }

        [Preserve]
        protected override void OnUpdate()
        {
            m_EnablePanelHotkey.Update(Mod.Settings == null || Mod.Settings.EnablePanelHotkey);

            Entity city = m_CitySystem.City;
            if (city == Entity.Null) return;

            EntityManager em = EntityManager;
            if (!em.HasComponent<SoeTreasury>(city) || !em.HasComponent<SoeCityPolicies>(city))
            {
                if (GameManager.instance != null && GameManager.instance.gameMode == GameMode.Game)
                {
                    SoeTreasuryInitSystem.EnsureInitialized(em, city);
                }
                if (!em.HasComponent<SoeTreasury>(city)) return;
            }

            // 在 Unity UIUpdate 阶段（非 Cohtml 原生回调内）安全冲刷全部入队操作，暂停时同样立即生效
            if (m_ConversionSystem != null && m_ConversionSystem.FlushPending())
            {
                m_ForceRefresh = true;
            }

            SoeTreasury treasury = em.GetComponentData<SoeTreasury>(city);
            SoeCityPolicies policies = em.HasComponent<SoeCityPolicies>(city)
                ? em.GetComponentData<SoeCityPolicies>(city)
                : SoeCityPolicies.CreateDefault();

            m_TreasuryBalance.Update(AmountText(treasury.m_Balance));
            m_CityMoney.Update(em.HasComponent<PlayerMoney>(city) ? em.GetComponentData<PlayerMoney>(city).money : 0);
            m_PendingRemit.Update(AmountText(treasury.m_PendingRemit));
            m_LifetimeRemitted.Update(AmountText(treasury.m_LifetimeRemitted));
            m_LifetimeSubsidy.Update(AmountText(treasury.m_LifetimeSubsidy));
            m_LifetimeIn.Update(AmountText(treasury.m_LifetimeExchangeIn));
            m_LifetimeOut.Update(AmountText(treasury.m_LifetimeExchangeOut));
            m_AutoRemit.Update(treasury.AutoRemit);
            m_AutoSubsidy.Update(treasury.AutoSubsidy);
            m_PolicyFlags.Update(policies.m_PolicyFlags);
            m_MinWage.Update(policies.m_MinWage);

            m_UnlimitedMoney.Update(em.HasComponent<PlayerMoney>(city)
                                    && em.GetComponentData<PlayerMoney>(city).m_Unlimited);

            bool pending = m_TransferSystem != null && m_TransferSystem.HasPending;
            m_TransferPending.Update(pending);
            m_TransferRemaining.Update((m_TransferSystem?.PendingRemaining ?? 0m).ToString(CultureInfo.InvariantCulture));
            m_TransferNotice.Update(m_TransferSystem?.LastNotice ?? string.Empty);

            m_SelectedBuildingJson.Update(BuildSelectedBuildingJson(em));

            int count = m_OwnedQuery.CalculateEntityCount();
            m_CompanyCount.Update(count);

            int ledgerCount = em.HasBuffer<SoeLedgerEntry>(city) ? em.GetBuffer<SoeLedgerEntry>(city, true).Length : 0;

            m_RefreshCounter++;
            bool periodicRefresh = m_RefreshCounter >= RefreshIntervalFrames;
            if (periodicRefresh) m_RefreshCounter = 0;

            bool force = m_ForceRefresh;
            m_ForceRefresh = false;

            if (force || periodicRefresh || count != m_LastCompanyCount)
            {
                m_LastCompanyCount = count;
                m_CompaniesJson.Update(BuildCompaniesJson(em, out decimal totalAssets, out int totalProtected));
                m_TotalCompanyAssets.Update(totalAssets.ToString(CultureInfo.InvariantCulture));
                m_TotalProtectedWorkers.Update(totalProtected);
                m_UnemployedCount.Update(CountWorkableUnemployed(em));
            }

            if (em.HasBuffer<SoeLedgerEntry>(city))
            {
                if (force || periodicRefresh || ledgerCount != m_LastLedgerCount)
                {
                    m_LastLedgerCount = ledgerCount;
                    DynamicBuffer<SoeLedgerEntry> buffer = em.GetBuffer<SoeLedgerEntry>(city, true);
                    m_LedgerJson.Update(BuildLedgerJson(buffer));
                }
            }
            else if (m_LastLedgerCount != 0)
            {
                m_LastLedgerCount = 0;
                m_LedgerJson.Update("[]");
            }
        }

        private int CountWorkableUnemployed(EntityManager em)
        {
            int raw = m_UnemployedQuery.CalculateEntityCount();
            if (raw <= 0) return 0;

            const int MaxSample = 2048;
            using NativeArray<Entity> arr = m_UnemployedQuery.ToEntityArray(Allocator.Temp);
            if (arr.Length <= 4096)
            {
                int eligible = 0;
                for (int i = 0; i < arr.Length; i++)
                {
                    if (SoeEmploymentSystem.IsEligibleUnemployed(em, arr[i], out _))
                        eligible++;
                }
                return eligible;
            }

            int sampled = 0;
            int step = arr.Length / MaxSample;
            if (step < 1) step = 1;
            int sampleChecked = 0;
            for (int i = 0; i < arr.Length && sampleChecked < MaxSample; i += step)
            {
                sampleChecked++;
                if (SoeEmploymentSystem.IsEligibleUnemployed(em, arr[i], out _))
                    sampled++;
            }
            if (sampleChecked <= 0) return 0;
            return (int)Math.Round(arr.Length * ((double)sampled / sampleChecked));
        }

        private string BuildSelectedBuildingJson(EntityManager em)
        {
            Entity selected = m_SelectedInfoUISystem != null ? m_SelectedInfoUISystem.selectedEntity : Entity.Null;
            if (!SoeBuildingInspector.TryInspectEntity(em, selected, out SoeSelectedSnapshot snap))
            {
                return "null";
            }

            var sb = new StringBuilder(256);
            sb.Append('{');
            sb.Append("\"building\":{\"index\":").Append(snap.Building.Index).Append(",\"version\":").Append(snap.Building.Version).Append("},");
            sb.Append("\"company\":{\"index\":").Append(snap.Company.Index).Append(",\"version\":").Append(snap.Company.Version).Append("},");
            sb.Append("\"isOwned\":").Append(snap.IsOwned ? "true" : "false").Append(',');
            sb.Append("\"canConvert\":").Append(snap.CanConvert ? "true" : "false").Append(',');
            sb.Append("\"hasCompany\":").Append(snap.HasCompany ? "true" : "false").Append(',');
            sb.Append("\"companyCash\":").Append(snap.CompanyCash).Append(',');
            AppendAmount(sb, "balance", snap.Balance).Append(',');
            AppendAmount(sb, "reserve", snap.Reserve).Append(',');
            AppendAmount(sb, "arrears", snap.Arrears).Append(',');
            sb.Append("\"dividendRate\":").Append(snap.DividendRate).Append(',');
            sb.Append("\"daysInLoss\":").Append(snap.DaysInLoss).Append(',');
            sb.Append("\"workerCount\":").Append(snap.WorkerCount).Append(',');
            sb.Append("\"maxWorkers\":").Append(snap.MaxWorkers).Append(',');
            sb.Append("\"customMaxWorkers\":").Append(snap.CustomMaxWorkers).Append(',');
            sb.Append("\"protectedCount\":").Append(snap.ProtectedCount);
            sb.Append('}');
            return sb.ToString();
        }

        private string BuildCompaniesJson(EntityManager em, out decimal totalAssets, out int totalProtected)
        {
            totalAssets = 0m;
            totalProtected = 0;
            var sb = new StringBuilder(256);
            sb.Append('[');
            using (NativeArray<Entity> list = m_OwnedQuery.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < list.Length; i++)
                {
                    Entity building = list[i];
                    if (!em.Exists(building) || !em.HasComponent<SoeBuildingOwned>(building)) continue;
                    SoeBuildingOwned o = em.GetComponentData<SoeBuildingOwned>(building);
                    totalAssets += o.m_Balance;
                    long reserve = DividendMath.ComputeMonthlyReserve(o.m_LastMonthWage, o.m_LastPeriodCost);
                    Entity company = o.m_Company;
                    if (!SoeCompanyLookup.IsOperatingCompany(em, company, out Entity prop) || prop != building)
                    {
                        company = SoeCompanyLookup.FindCompanyOfBuilding(em, building);
                    }
                    bool hasCompany = SoeCompanyLookup.TryGetCompanyCash(em, company, out int companyCash);

                    SoeSelectedSnapshot empSnap = default;
                    SoeBuildingInspector.FillEmploymentStats(em, building, company, ref empSnap);
                    totalProtected += empSnap.ProtectedCount > 0 ? empSnap.ProtectedCount : empSnap.WorkerCount;

                    if (sb.Length > 1) sb.Append(',');
                    sb.Append('{');
                    sb.Append("\"building\":").Append(building.Index).Append(',');
                    sb.Append("\"version\":").Append(building.Version).Append(',');
                    sb.Append("\"company\":").Append(company.Index).Append(',');
                    sb.Append("\"companyVersion\":").Append(company.Version).Append(',');
                    sb.Append("\"hasCompany\":").Append(hasCompany ? "true" : "false").Append(',');
                    sb.Append("\"companyCash\":").Append(companyCash).Append(',');
                    AppendAmount(sb, "balance", o.m_Balance).Append(',');
                    AppendAmount(sb, "reserve", reserve).Append(',');
                    AppendAmount(sb, "lastProfit", o.m_LastMonthProfit).Append(',');
                    AppendAmount(sb, "arrears", SoeWageDebt.Outstanding(em, building, o.m_Arrears)).Append(',');
                    sb.Append("\"dividendRate\":").Append(o.m_DividendRate).Append(',');
                    sb.Append("\"wageMultiplier\":").Append(o.m_WageMultiplier).Append(',');
                    sb.Append("\"prodIntensity\":").Append(o.m_ProdIntensity).Append(',');
                    sb.Append("\"daysInLoss\":").Append(o.m_DaysInLoss).Append(',');
                    sb.Append("\"lossAlert\":").Append(o.m_DaysInLoss > o.m_LossToleranceDays ? "true" : "false").Append(',');
                    AppendAmount(sb, "remitted", o.m_LifetimeRemitted).Append(',');
                    AppendAmount(sb, "subsidy", o.m_LifetimeSubsidy).Append(',');
                    sb.Append("\"workerCount\":").Append(empSnap.WorkerCount).Append(',');
                    sb.Append("\"maxWorkers\":").Append(empSnap.MaxWorkers).Append(',');
                    sb.Append("\"customMaxWorkers\":").Append(empSnap.CustomMaxWorkers).Append(',');
                    sb.Append("\"protectedCount\":").Append(empSnap.ProtectedCount).Append(',');
                    sb.Append("\"flags\":").Append(o.m_Flags);
                    sb.Append('}');
                }
            }
            sb.Append(']');
            return sb.ToString();
        }

        private static string BuildLedgerJson(DynamicBuffer<SoeLedgerEntry> buffer)
        {
            var sb = new StringBuilder(256);
            sb.Append('[');
            int start = buffer.Length > 25 ? buffer.Length - 25 : 0;
            bool first = true;
            for (int i = buffer.Length - 1; i >= start; i--)
            {
                SoeLedgerEntry e = buffer[i];
                if (!first) sb.Append(',');
                first = false;
                sb.Append('{');
                sb.Append("\"day\":").Append(e.m_Day).Append(',');
                sb.Append("\"kind\":").Append(e.m_Kind).Append(',');
                sb.Append("\"scope\":").Append(e.m_Scope).Append(',');
                AppendAmount(sb, "amount", e.m_Amount).Append(',');
                AppendAmount(sb, "balanceAfter", e.m_BalanceAfter);
                sb.Append('}');
            }
            sb.Append(']');
            return sb.ToString();
        }

        internal static string AmountText(long amount) => amount.ToString(CultureInfo.InvariantCulture);

        private static StringBuilder AppendAmount(StringBuilder json, string key, long amount) =>
            json.Append('"').Append(key).Append("\":\"").Append(AmountText(amount)).Append('"');
    }
}
