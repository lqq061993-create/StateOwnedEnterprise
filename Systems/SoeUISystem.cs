using System;
using System.Globalization;
using System.Text;
using Colossal.Serialization.Entities;
using Colossal.UI.Binding;
using Game;
using Game.Buildings;
using Game.City;
using Game.Common;
using Game.SceneFlow;
using Game.Simulation;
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

        // 绑定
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
        private ValueBinding<string> m_CompaniesJson;
        private ValueBinding<string> m_LedgerJson;
        private ValueBinding<string> m_SelectedBuildingJson;
        private ValueBinding<bool> m_EnablePanelHotkey;

        // 缓存用于刷新判断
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
                None = new[] { ComponentType.ReadOnly<Deleted>() },
            });

            // The bridge has no default Int64 writer, and JS numbers round large values.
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
            AddBinding(m_CompaniesJson = new ValueBinding<string>(Group, "companiesJson", "[]"));
            AddBinding(m_LedgerJson = new ValueBinding<string>(Group, "ledgerJson", "[]"));
            AddBinding(m_SelectedBuildingJson = new ValueBinding<string>(Group, "selectedBuildingJson", "null"));
            AddBinding(m_EnablePanelHotkey = new ValueBinding<bool>(Group, "enablePanelHotkey", true));

            // 触发命令
            AddBinding(new TriggerBinding<string>(Group, "deposit", amount => RequestTransfer(SoeTransferRequest.Dir.Deposit, amount)));
            AddBinding(new TriggerBinding<string>(Group, "withdraw", amount => RequestTransfer(SoeTransferRequest.Dir.Withdraw, amount)));
            AddBinding(new TriggerBinding(Group, "cancelTransfer", OnCancelTransfer));
            AddBinding(new TriggerBinding<bool>(Group, "setAutoRemit", OnSetAutoRemit));
            AddBinding(new TriggerBinding<bool>(Group, "setAutoSubsidy", OnSetAutoSubsidy));
            AddBinding(new TriggerBinding<Entity>(Group, "convert", OnConvert));
            AddBinding(new TriggerBinding<Entity>(Group, "revert", OnRevert));
            AddBinding(new TriggerBinding<Entity, string>(Group, "companyToSoe", (entity, amount) => RequestCompanyCashTransfer(entity, true, amount)));
            AddBinding(new TriggerBinding<Entity, string>(Group, "soeToCompany", (entity, amount) => RequestCompanyCashTransfer(entity, false, amount)));
            AddBinding(new TriggerBinding(Group, "confirmPendingRemit", OnConfirmPendingRemit));
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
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
            m_CompaniesJson?.Update("[]");
            m_LedgerJson?.Update("[]");
            m_SelectedBuildingJson?.Update("null");
        }

        private void RequestTransfer(SoeTransferRequest.Dir direction, string text)
        {
            if (TransferMath.TryParseAmount(text, out long amount))
            {
                m_TransferSystem.RequestTransfer(direction, amount);
            }
        }

        private void OnCancelTransfer() => m_TransferSystem?.CancelPending();
        private void OnConvert(Entity entity)
        {
            if (m_ConversionSystem != null)
            {
                m_ConversionSystem.RequestConvert(entity);
                m_ConversionSystem.FlushPending();
            }
            m_ForceRefresh = true;
        }
        private void OnRevert(Entity entity)
        {
            if (m_ConversionSystem != null)
            {
                m_ConversionSystem.RequestRevert(entity);
                m_ConversionSystem.FlushPending();
            }
            m_ForceRefresh = true;
        }

        private void RequestCompanyCashTransfer(Entity entity, bool toSoe, string text)
        {
            if (m_ConversionSystem == null || !TransferMath.TryParseAmount(text, out long amount))
                return;
            m_ConversionSystem.RequestCompanyCashTransfer(entity, toSoe, amount);
            m_ConversionSystem.FlushPending();
            m_ForceRefresh = true;
        }

        private void OnSetAutoRemit(bool value) => SetTreasuryFlag(SoeTreasury.FlagAutoRemit, value);
        private void OnSetAutoSubsidy(bool value) => SetTreasuryFlag(SoeTreasury.FlagAutoSubsidy, value);

        private void SetTreasuryFlag(byte flag, bool value)
        {
            Entity city = m_CitySystem.City;
            if (city == Entity.Null) return;
            EntityManager em = EntityManager;
            if (!em.HasComponent<SoeTreasury>(city)) return;
            SoeTreasury t = em.GetComponentData<SoeTreasury>(city);
            if (flag == SoeTreasury.FlagAutoRemit) t.AutoRemit = value;
            else if (flag == SoeTreasury.FlagAutoSubsidy) t.AutoSubsidy = value;
            em.SetComponentData(city, t);
        }

        private void OnConfirmPendingRemit()
        {
            Entity city = m_CitySystem.City;
            if (city == Entity.Null) return;
            EntityManager em = EntityManager;
            if (!em.HasComponent<SoeTreasury>(city)) return;

            SoeTreasury t = em.GetComponentData<SoeTreasury>(city);
            if (t.m_PendingRemit <= 0L) return;

            long amount = t.m_PendingRemit;
            if (!TransferMath.TryAdd(t.m_Balance, amount, out long nb))
            {
                Mod.Log?.Warn($"[SOE] confirmPendingRemit skipped: treasury overflow (pending={amount}, balance={t.m_Balance})");
                return;
            }

            t.m_PendingRemit = 0L;
            t.m_Balance = nb;
            t.m_LifetimeRemitted = TransferMath.TryAdd(t.m_LifetimeRemitted, amount, out long lr) ? lr : long.MaxValue;
            em.SetComponentData(city, t);
            SoeLedger.Append(em, city, SoeLedgerEntry.KindRemit,
                SoeLedgerEntry.ScopeTreasury, Entity.Null, amount, t.m_Balance);
            m_ForceRefresh = true;
        }

        [Preserve]
        protected override void OnUpdate()
        {
            m_EnablePanelHotkey.Update(Mod.Settings == null || Mod.Settings.EnablePanelHotkey);

            Entity city = m_CitySystem.City;
            if (city == Entity.Null) return;

            EntityManager em = EntityManager;
            if (!em.HasComponent<SoeTreasury>(city))
            {
                if (GameManager.instance != null && GameManager.instance.gameMode == GameMode.Game)
                {
                    SoeTreasuryInitSystem.EnsureInitialized(em, city);
                }
                if (!em.HasComponent<SoeTreasury>(city)) return;
            }

            SoeTreasury treasury = em.GetComponentData<SoeTreasury>(city);

            m_TreasuryBalance.Update(AmountText(treasury.m_Balance));
            m_CityMoney.Update(em.HasComponent<PlayerMoney>(city) ? em.GetComponentData<PlayerMoney>(city).money : 0);
            m_PendingRemit.Update(AmountText(treasury.m_PendingRemit));
            m_LifetimeRemitted.Update(AmountText(treasury.m_LifetimeRemitted));
            m_LifetimeSubsidy.Update(AmountText(treasury.m_LifetimeSubsidy));
            m_LifetimeIn.Update(AmountText(treasury.m_LifetimeExchangeIn));
            m_LifetimeOut.Update(AmountText(treasury.m_LifetimeExchangeOut));
            m_AutoRemit.Update(treasury.AutoRemit);
            m_AutoSubsidy.Update(treasury.AutoSubsidy);

            m_UnlimitedMoney.Update(em.HasComponent<PlayerMoney>(city)
                                    && em.GetComponentData<PlayerMoney>(city).m_Unlimited);

            bool pending = m_TransferSystem != null && m_TransferSystem.HasPending;
            m_TransferPending.Update(pending);
            m_TransferRemaining.Update((m_TransferSystem?.PendingRemaining ?? 0m).ToString(CultureInfo.InvariantCulture));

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
                m_CompaniesJson.Update(BuildCompaniesJson(em, out decimal totalAssets));
                m_TotalCompanyAssets.Update(totalAssets.ToString(CultureInfo.InvariantCulture));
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

        private string BuildSelectedBuildingJson(EntityManager em)
        {
            Entity selected = m_SelectedInfoUISystem != null ? m_SelectedInfoUISystem.selectedEntity : Entity.Null;
            if (!SoeSelectedInfoSection.TryInspectEntity(em, selected, out SoeSelectedSnapshot snap))
            {
                return "null";
            }

            var sb = new StringBuilder(192);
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
            sb.Append("\"daysInLoss\":").Append(snap.DaysInLoss);
            sb.Append('}');
            return sb.ToString();
        }

        private string BuildCompaniesJson(EntityManager em, out decimal totalAssets)
        {
            totalAssets = 0m;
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
                    AppendAmount(sb, "arrears", o.m_Arrears).Append(',');
                    sb.Append("\"dividendRate\":").Append(o.m_DividendRate).Append(',');
                    sb.Append("\"wageMultiplier\":").Append(o.m_WageMultiplier).Append(',');
                    sb.Append("\"prodIntensity\":").Append(o.m_ProdIntensity).Append(',');
                    sb.Append("\"daysInLoss\":").Append(o.m_DaysInLoss).Append(',');
                    sb.Append("\"lossAlert\":").Append(o.m_DaysInLoss > o.m_LossToleranceDays ? "true" : "false").Append(',');
                    AppendAmount(sb, "remitted", o.m_LifetimeRemitted).Append(',');
                    AppendAmount(sb, "subsidy", o.m_LifetimeSubsidy).Append(',');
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
            int start = buffer.Length > 20 ? buffer.Length - 20 : 0;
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
