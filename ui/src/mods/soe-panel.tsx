import React, { useCallback, useEffect, useMemo, useState } from "react";
import { trigger } from "cs2/api";
import { useLocalization } from "cs2/l10n";
import {
    autoRemit$,
    autoSubsidy$,
    cityMoney$,
    companiesJson$,
    companyCount$,
    enablePanelHotkey$,
    EntityRef,
    formatMoney,
    hasFlag,
    LEDGER_KIND_FALLBACK,
    ledgerJson$,
    lifetimeIn$,
    lifetimeOut$,
    lifetimeRemitted$,
    lifetimeSubsidy$,
    minWage$,
    parseCompanies,
    parseLedger,
    parseSelectedBuilding,
    parseTransferAmount,
    pendingRemit$,
    POLICY_CASHFLOW_BAILOUT,
    POLICY_EFFICIENCY_BOOST,
    POLICY_HIRE_UNEMPLOYED,
    POLICY_IRON_RICE_BOWL,
    POLICY_MIN_WAGE,
    POLICY_PRICE_CONCESSION,
    modVersion$,
    policyFlags$,
    selectedBuildingJson$,
    subtractNonNegativeDecimal,
    totalCompanyAssets$,
    totalProtectedWorkers$,
    transferPending$,
    transferNotice$,
    transferRemaining$,
    treasuryBalance$,
    unemployedCount$,
    unlimitedMoney$,
    usePanelOpen,
    useValue,
} from "./soe-bindings";
import { SoeTransferSlider } from "./soe-transfer-slider";

const GROUP = "soe";

type Tab = "treasury" | "companies" | "policies" | "report";
type TreasuryDir = "deposit" | "withdraw";
type CompanyPair = "treasury_soe" | "soe_company";
type CompanySubDir = "in" | "out";

interface CompanyControlState {
    pair: CompanyPair;
    dir: CompanySubDir;
    amountText: string;
    workersText: string;
}

const POLICY_DEFS = [
    {
        flag: POLICY_IRON_RICE_BOWL,
        titleKey: "SOE:POLICY_1_TITLE",
        titleFallback: "Iron Rice Bowl Protection",
        descKey: "SOE:POLICY_1_DESC",
        descFallback: "Forbid firing SOE workers unless deceased or privatized, block MovingAway, and freeze wage cuts.",
        accent: "#38bdf8",
    },
    {
        flag: POLICY_HIRE_UNEMPLOYED,
        titleKey: "SOE:POLICY_2_TITLE",
        titleFallback: "Unemployed Hiring Guarantee",
        descKey: "SOE:POLICY_2_DESC",
        descFallback: "Automatically recruit eligible local unemployed citizens to fill open SOE headcount.",
        accent: "#34d399",
    },
    {
        flag: POLICY_MIN_WAGE,
        titleKey: "SOE:POLICY_3_TITLE",
        titleFallback: "Minimum Wage Guarantee",
        descKey: "SOE:POLICY_3_DESC",
        descFallback: "Pay real cash wage top-ups directly to employee households whenever vanilla wages fall short.",
        accent: "#fbbf24",
    },
    {
        flag: POLICY_EFFICIENCY_BOOST,
        titleKey: "SOE:POLICY_4_TITLE",
        titleFallback: "Efficiency Incentive Plan",
        descKey: "SOE:POLICY_4_DESC",
        descFallback: "Grant +15% building Efficiency to all SOEs; deduct 5% of positive profit as incentive cost.",
        accent: "#a78bfa",
    },
    {
        flag: POLICY_PRICE_CONCESSION,
        titleKey: "SOE:POLICY_5_TITLE",
        titleFallback: "Livelihood Price Concession",
        descKey: "SOE:POLICY_5_DESC",
        descFallback: "Lower effective SOE dividend remittance rate by 20 percentage points to retain working capital.",
        accent: "#f472b6",
    },
    {
        flag: POLICY_CASHFLOW_BAILOUT,
        titleKey: "SOE:POLICY_6_TITLE",
        titleFallback: "Treasury Cashflow Bailout",
        descKey: "SOE:POLICY_6_DESC",
        descFallback: "Auto-top-up company cash to 50% of monthly operating cost from SOE/treasury balance at settlement.",
        accent: "#fb7185",
    },
];

export const SoePanel: React.FC = () => {
    const { translate } = useLocalization();
    const t = useCallback((id: string, fallback: string) => translate(id) ?? fallback, [translate]);

    const [open, setOpen] = usePanelOpen();
    const [tab, setTab] = useState<Tab>("treasury");
    const [treasuryDir, setTreasuryDir] = useState<TreasuryDir>("deposit");
    const [amountText, setAmountText] = useState("100000");
    const [minWageText, setMinWageText] = useState("2500");
    const [companyControls, setCompanyControls] = useState<Record<string, CompanyControlState>>({});

    const balance = useValue(treasuryBalance$);
    const money = useValue(cityMoney$);
    const pendingRemit = useValue(pendingRemit$);
    const remitted = useValue(lifetimeRemitted$);
    const subsidy = useValue(lifetimeSubsidy$);
    const lifeIn = useValue(lifetimeIn$);
    const lifeOut = useValue(lifetimeOut$);
    const autoRemit = useValue(autoRemit$);
    const autoSubsidy = useValue(autoSubsidy$);
    const transferPending = useValue(transferPending$);
    const transferNotice = useValue(transferNotice$);
    const transferRemaining = useValue(transferRemaining$);
    const unlimited = useValue(unlimitedMoney$);
    const companyCount = useValue(companyCount$);
    const totalAssets = useValue(totalCompanyAssets$);
    const totalProtected = useValue(totalProtectedWorkers$);
    const unemployedCount = useValue(unemployedCount$);
    const policyFlags = useValue(policyFlags$);
    const minWage = useValue(minWage$);
    const companiesJson = useValue(companiesJson$);
    const ledgerJson = useValue(ledgerJson$);
    const selectedBuildingJson = useValue(selectedBuildingJson$);
    const enableHotkey = useValue(enablePanelHotkey$);
    const modVersion = useValue(modVersion$);

    useEffect(() => {
        setMinWageText(String(minWage));
    }, [minWage]);

    useEffect(() => {
        if (!enableHotkey) return;
        const onKeyDown = (e: KeyboardEvent) => {
            if (!e.altKey || e.ctrlKey || e.metaKey || e.shiftKey) return;
            if (e.key !== "e" && e.key !== "E" && e.code !== "KeyE") return;
            const active = document.activeElement as HTMLElement | null;
            if (
                active &&
                (active.tagName === "INPUT" ||
                    active.tagName === "TEXTAREA" ||
                    active.tagName === "SELECT" ||
                    active.isContentEditable)
            ) {
                return;
            }
            e.preventDefault();
            setOpen((prev) => !prev);
        };
        window.addEventListener("keydown", onKeyDown);
        return () => window.removeEventListener("keydown", onKeyDown);
    }, [enableHotkey, setOpen]);

    const companies = useMemo(() => parseCompanies(companiesJson), [companiesJson]);
    const ledger = useMemo(() => parseLedger(ledgerJson), [ledgerJson]);
    const selectedBuilding = useMemo(
        () => parseSelectedBuilding(selectedBuildingJson),
        [selectedBuildingJson]
    );

    const parsedAmount = useMemo(() => parseTransferAmount(amountText), [amountText]);
    const hasInvalidAmount = amountText.trim().length > 0 && parsedAmount === null;

    const getControl = useCallback(
        (key: string, defaultWorkers: number): CompanyControlState =>
            companyControls[key] ?? {
                pair: "soe_company",
                dir: "in",
                amountText: "10000",
                workersText: String(defaultWorkers > 0 ? defaultWorkers : 20),
            },
        [companyControls]
    );

    const patchControl = useCallback(
        (key: string, defaultWorkers: number, patch: Partial<CompanyControlState>) => {
            setCompanyControls((prev) => {
                const cur = prev[key] ?? {
                    pair: "soe_company" as CompanyPair,
                    dir: "in" as CompanySubDir,
                    amountText: "10000",
                    workersText: String(defaultWorkers > 0 ? defaultWorkers : 20),
                };
                return { ...prev, [key]: { ...cur, ...patch } };
            });
        },
        []
    );

    if (!open) {
        return null;
    }

    const hasTreasuryBalance = balance !== "0" && !balance.startsWith("-");
    const treasurySourceMax = treasuryDir === "deposit" ? Math.max(0, money) : balance;

    return (
        <div style={styles.panel}>
            <div style={styles.neonTopBar} />

            <div style={styles.header}>
                <div style={styles.headerTitleWrap}>
                    <span style={styles.title}>{t("SOE:PANEL_TITLE", "State-Owned Enterprises")}</span>
                    <span style={styles.versionBadge}>v{modVersion}</span>
                </div>
                <button style={styles.close} onClick={() => setOpen(false)}>×</button>
            </div>

            <div style={styles.kpiBar}>
                <KpiCard
                    label={t("SOE:TREASURY_BALANCE", "Treasury balance")}
                    value={formatMoney(balance)}
                    accent="#38bdf8"
                />
                <KpiCard
                    label={t("SOE:CITY_MONEY", "City funds")}
                    value={formatMoney(money)}
                    accent="#a78bfa"
                />
                <KpiCard
                    label={t("SOE:TOTAL_ASSETS", "Total enterprise assets")}
                    value={formatMoney(totalAssets)}
                    accent="#f472b6"
                />
                <KpiCard
                    label={t("SOE:KPI_PROTECTED", "SOE workers")}
                    value={`${totalProtected} (${t("SOE:KPI_UNEMPLOYED", "Unemployed")}: ${unemployedCount})`}
                    accent="#34d399"
                />
            </div>

            <div style={styles.tabs}>
                <TabButton id="treasury" label={t("SOE:TAB_TREASURY", "Treasury")} active={tab} onClick={setTab} />
                <TabButton
                    id="companies"
                    label={`${t("SOE:TAB_COMPANIES", "Enterprises")} (${companyCount})`}
                    active={tab}
                    onClick={setTab}
                />
                <TabButton id="policies" label={t("SOE:TAB_POLICIES", "Policies")} active={tab} onClick={setTab} />
                <TabButton id="report" label={t("SOE:TAB_REPORT", "Report")} active={tab} onClick={setTab} />
            </div>

            <div style={styles.body}>
                {tab === "treasury" && (
                    <>
                        {unlimited && (
                            <div style={styles.warn}>
                                {t("SOE:UNLIMITED_REFUSED", "Unlimited money: transfers off")}
                            </div>
                        )}

                        {pendingRemit !== "0" && !pendingRemit.startsWith("-") && (
                            <div style={styles.pendingBox}>
                                <span>
                                    {t("SOE:PENDING_REMIT_LABEL", "Pending remit")} {formatMoney(pendingRemit)}
                                </span>
                                <button
                                    style={styles.smallButton}
                                    onClick={() => trigger(GROUP, "confirmPendingRemit")}
                                >
                                    {t("SOE:CONFIRM_REMIT_BTN", "Move to treasury")}
                                </button>
                            </div>
                        )}

                        <div style={styles.glassCard}>
                            <div style={styles.dirSwitchRow}>
                                <button
                                    style={{
                                        ...styles.dirBtn,
                                        ...(treasuryDir === "deposit" ? styles.dirBtnActiveCyan : {}),
                                    }}
                                    onClick={() => setTreasuryDir("deposit")}
                                >
                                    {t("SOE:CITY_MONEY", "City funds")} → {t("SOE:TAB_TREASURY", "Treasury")}
                                </button>
                                <button
                                    style={{
                                        ...styles.dirBtn,
                                        ...(treasuryDir === "withdraw" ? styles.dirBtnActivePink : {}),
                                    }}
                                    onClick={() => setTreasuryDir("withdraw")}
                                >
                                    {t("SOE:TAB_TREASURY", "Treasury")} → {t("SOE:CITY_MONEY", "City funds")}
                                </button>
                            </div>

                            <SoeTransferSlider
                                available={treasurySourceMax}
                                valueText={amountText}
                                onChangeText={setAmountText}
                                placeholder={t("SOE:AMOUNT", "Amount")}
                                disabled={unlimited}
                                maxLabel={
                                    treasuryDir === "deposit"
                                        ? t("SOE:CITY_MONEY", "City funds")
                                        : t("SOE:TREASURY_BALANCE", "Treasury balance")
                                }
                                accentGradient={
                                    treasuryDir === "deposit"
                                        ? "linear-gradient(90deg, #00e5ff 0%, #6366f1 55%, #a855f7 100%)"
                                        : "linear-gradient(90deg, #f472b6 0%, #fb7185 50%, #f59e0b 100%)"
                                }
                            />

                            {hasInvalidAmount && (
                                <div style={styles.warn}>
                                    {t("SOE:INVALID_AMOUNT", "Enter a whole number from 1 to 9,223,372,036,854,775,807.")}
                                </div>
                            )}

                            <div style={styles.actionRow}>
                                {treasuryDir === "deposit" ? (
                                    <button
                                        style={styles.gradientPrimary}
                                        disabled={unlimited || !parsedAmount || money <= 0}
                                        onClick={() => parsedAmount && trigger(GROUP, "deposit", parsedAmount)}
                                    >
                                        {t("SOE:DEPOSIT", "Deposit")} {parsedAmount ? formatMoney(parsedAmount) : ""}
                                    </button>
                                ) : (
                                    <button
                                        style={styles.gradientWarm}
                                        disabled={unlimited || !parsedAmount || !hasTreasuryBalance}
                                        onClick={() => parsedAmount && trigger(GROUP, "withdraw", parsedAmount)}
                                    >
                                        {t("SOE:WITHDRAW", "Withdraw")} {parsedAmount ? formatMoney(parsedAmount) : ""}
                                    </button>
                                )}
                            </div>
                        </div>

                        {transferPending && (
                            <div style={styles.pendingBox}>
                                <span>
                                    {t("SOE:TRANSFER_REMAINING", "Transferring, remaining")} {formatMoney(transferRemaining)}
                                </span>
                                <button
                                    style={styles.smallButton}
                                    onClick={() => trigger(GROUP, "cancelTransfer")}
                                >
                                    {t("SOE:CANCEL", "Cancel")}
                                </button>
                            </div>
                        )}

                        {transferNotice ? <div style={styles.noticeBox}>{transferNotice}</div> : null}

                        <div style={styles.switchRow}>
                            <label style={styles.switchLabel}>
                                <input
                                    type="checkbox"
                                    checked={autoRemit}
                                    onChange={(e) => trigger(GROUP, "setAutoRemit", e.target.checked)}
                                />
                                {t("SOE:AUTO_REMIT", "Auto remit (off by default)")}
                            </label>
                            <label style={styles.switchLabel}>
                                <input
                                    type="checkbox"
                                    checked={autoSubsidy}
                                    onChange={(e) => trigger(GROUP, "setAutoSubsidy", e.target.checked)}
                                />
                                {t("SOE:AUTO_SUBSIDY", "Auto subsidy")}
                            </label>
                        </div>

                        <SectionTitle>{t("SOE:LEDGER", "Recent activity")}</SectionTitle>
                        <div style={styles.ledgerList}>
                            {ledger.length === 0 && (
                                <div style={styles.empty}>{t("SOE:NO_LEDGER", "No activity yet")}</div>
                            )}
                            {ledger.map((row, i) => {
                                const scopeLabel =
                                    row.scope === 0
                                        ? t("SOE:SCOPE_TREASURY", "Treasury")
                                        : t("SOE:SCOPE_COMPANY", "Enterprise");
                                const kindLabel = t(
                                    `SOE:LEDGER_KIND_${row.kind}`,
                                    LEDGER_KIND_FALLBACK[row.kind] ?? String(row.kind)
                                );
                                const isNeg = row.amount.startsWith("-");
                                const showPlus = !isNeg && row.amount !== "0";
                                return (
                                    <div key={i} style={styles.ledgerRow}>
                                        <span style={styles.ledgerKind}>
                                            [{scopeLabel}] {kindLabel}
                                        </span>
                                        <span
                                            style={{
                                                ...styles.ledgerAmount,
                                                color: isNeg ? "#fb7185" : "#4ade80",
                                            }}
                                        >
                                            {showPlus ? "+" : ""}{formatMoney(row.amount)}
                                        </span>
                                        <span style={styles.ledgerBalance}>{formatMoney(row.balanceAfter)}</span>
                                    </div>
                                );
                            })}
                        </div>
                    </>
                )}

                {tab === "companies" && (
                    <>
                        <div style={styles.selectedCard}>
                            <div style={styles.companyHead}>
                                <span>{t("SOE:SELECTED_CARD_TITLE", "Selected building")}</span>
                                {selectedBuilding && (
                                    <span style={{ color: selectedBuilding.isOwned ? "#38bdf8" : "#94a3b8" }}>
                                        {t("SOE:BUILDING_PREFIX", "Building #")}{selectedBuilding.building.index}
                                    </span>
                                )}
                            </div>
                            {!selectedBuilding ? (
                                <div style={styles.empty}>
                                    {t("SOE:SELECTED_NONE", "Select an operating building on the map to nationalize or manage it.")}
                                </div>
                            ) : (
                                <>
                                    <Row
                                        label={selectedBuilding.isOwned ? t("SOE:STATUS_SOE", "State-Owned Enterprise") : t("SOE:STATUS_PRIVATE", "Private operating company")}
                                        value={selectedBuilding.isOwned ? `${formatMoney(selectedBuilding.balance)} / ${formatMoney(selectedBuilding.reserve)}` : "-"}
                                    />
                                    {selectedBuilding.hasCompany && (
                                        <Row
                                            label={t("SOE:COMPANY_CASH", "Company cash")}
                                            value={formatMoney(selectedBuilding.companyCash)}
                                        />
                                    )}
                                    <Row
                                        label={t("SOE:WORKERS_LABEL", "Employees (protected)")}
                                        value={`${selectedBuilding.workerCount} / ${selectedBuilding.maxWorkers} (${selectedBuilding.protectedCount})`}
                                    />
                                    <div style={styles.actionRow}>
                                        {selectedBuilding.isOwned ? (
                                            <button
                                                style={styles.smallButton}
                                                onClick={() => trigger(GROUP, "revert", selectedBuilding.building)}
                                            >
                                                {t("SOE:REVERT", "Privatize")}
                                            </button>
                                        ) : selectedBuilding.canConvert ? (
                                            <button
                                                style={styles.gradientPrimary}
                                                onClick={() => trigger(GROUP, "convert", selectedBuilding.building)}
                                            >
                                                {t("SOE:CONVERT", "Nationalize")}
                                            </button>
                                        ) : null}
                                    </div>
                                </>
                            )}
                        </div>

                        {companies.length === 0 && (
                            <div style={styles.empty}>
                                {t("SOE:EMPTY_STATE", "No state-owned enterprises yet.")}
                            </div>
                        )}

                        {companies.map((c) => {
                            const cardKey = `${c.building}:${c.version}`;
                            const building: EntityRef = { index: c.building, version: c.version };
                            const ctrl = getControl(cardKey, c.customMaxWorkers > 0 ? c.customMaxWorkers : c.maxWorkers);
                            const hasArrears = c.arrears !== "0";
                            const isLoss = c.lastProfit.startsWith("-");
                            const withdrawableToTreasury = subtractNonNegativeDecimal(c.balance, c.reserve);

                            let pairAvailable: string | number = "0";
                            let pairMaxLabel = "";
                            let triggerEvent = "companyToSoe";
                            let actionBtnLabel = t("SOE:COMPANY_TO_SOE", "Move to SOE");

                            if (ctrl.pair === "treasury_soe") {
                                if (ctrl.dir === "in") {
                                    pairAvailable = balance;
                                    pairMaxLabel = t("SOE:TREASURY_BALANCE", "Treasury balance");
                                    triggerEvent = "treasuryToSoe";
                                    actionBtnLabel = t("SOE:TREASURY_TO_SOE", "Inject from treasury");
                                } else {
                                    pairAvailable = withdrawableToTreasury;
                                    pairMaxLabel = t("SOE:RESERVE_HINT", "Above 30d reserve");
                                    triggerEvent = "soeToTreasury";
                                    actionBtnLabel = t("SOE:SOE_TO_TREASURY", "Extract to treasury");
                                }
                            } else {
                                if (ctrl.dir === "in") {
                                    pairAvailable = Math.max(0, c.companyCash);
                                    pairMaxLabel = t("SOE:COMPANY_CASH", "Company cash");
                                    triggerEvent = "companyToSoe";
                                    actionBtnLabel = t("SOE:COMPANY_TO_SOE", "Move to SOE");
                                } else {
                                    pairAvailable = c.balance;
                                    pairMaxLabel = t("SOE:ACCOUNT_BALANCE", "Account balance");
                                    triggerEvent = "soeToCompany";
                                    actionBtnLabel = t("SOE:SOE_TO_COMPANY", "Move to company");
                                }
                            }

                            const validPairAmount = parseTransferAmount(ctrl.amountText);
                            const parsedWorkers = Number(ctrl.workersText.replace(/[^\d]/g, ""));
                            const validWorkers = Number.isFinite(parsedWorkers) && parsedWorkers >= 1 && parsedWorkers <= 500;
                            const ironActive = hasFlag(policyFlags, POLICY_IRON_RICE_BOWL);

                            return (
                                <div key={cardKey} style={styles.companyCard}>
                                    <div style={styles.companyHead}>
                                        <div style={styles.headLeft}>
                                            <span>{t("SOE:BUILDING_PREFIX", "Building #")}{c.building}</span>
                                            {ironActive && (
                                                <span style={styles.protectedPill}>
                                                    {t("SOE:PROTECTED_BADGE", "No-Layoff")}
                                                </span>
                                            )}
                                        </div>
                                        <span style={{ color: hasArrears ? "#fb7185" : "#4ade80" }}>
                                            {hasArrears
                                                ? `${t("SOE:ARREARS", "Arrears")} ${formatMoney(c.arrears)}`
                                                : t("SOE:STATUS_NORMAL", "Healthy")}
                                        </span>
                                    </div>

                                    <Row
                                        label={t("SOE:BALANCE_RESERVE", "Balance / 30d reserve")}
                                        value={`${formatMoney(c.balance)} / ${formatMoney(c.reserve)}`}
                                    />
                                    {c.hasCompany && (
                                        <Row
                                            label={t("SOE:COMPANY_CASH", "Company cash")}
                                            value={formatMoney(c.companyCash)}
                                        />
                                    )}
                                    <Row
                                        label={t("SOE:WORKERS_LABEL", "Employees (protected)")}
                                        value={`${c.workerCount} / ${c.maxWorkers} (${c.protectedCount})`}
                                    />
                                    <Row
                                        label={t("SOE:LAST_PROFIT", "Last profit/loss")}
                                        value={`${!isLoss && c.lastProfit !== "0" ? "+" : ""}${formatMoney(c.lastProfit)}`}
                                        valueColor={isLoss ? "#fb7185" : "#4ade80"}
                                    />
                                    <Row label={t("SOE:DIVIDEND_RATE", "Dividend rate")} value={`${c.dividendRate}%`} />

                                    {/* 自定义员工编制（铁饭碗保护下不可低于在职人数） */}
                                    <div style={styles.subBox}>
                                        <div style={styles.subBoxTitle}>
                                            {t("SOE:CUSTOM_WORKERS", "Custom headcount (1-500)")}
                                        </div>
                                        <SoeTransferSlider
                                            available={500}
                                            valueText={ctrl.workersText}
                                            onChangeText={(txt) => patchControl(cardKey, c.maxWorkers, { workersText: txt })}
                                            placeholder="1-500"
                                            maxLabel="Max"
                                            accentGradient="linear-gradient(90deg, #34d399 0%, #38bdf8 60%, #818cf8 100%)"
                                        />
                                        <div style={styles.actionRow}>
                                            <button
                                                style={styles.smallButton}
                                                disabled={!validWorkers}
                                                onClick={() =>
                                                    validWorkers && trigger(GROUP, "setCustomMaxWorkers", building, Math.round(parsedWorkers))
                                                }
                                            >
                                                {t("SOE:APPLY_WORKERS", "Apply")}
                                            </button>
                                            <button
                                                style={styles.smallButton}
                                                onClick={() => trigger(GROUP, "setCustomMaxWorkers", building, 0)}
                                            >
                                                {t("SOE:RESET_WORKERS", "Auto")}
                                            </button>
                                        </div>
                                    </div>

                                    {/* 炫彩进度条：国库 ↔ 国企 / 国企 ↔ 公司 互转 */}
                                    <div style={styles.subBox}>
                                        <div style={styles.dirSwitchRow}>
                                            <button
                                                style={{
                                                    ...styles.dirBtn,
                                                    ...(ctrl.pair === "treasury_soe" ? styles.dirBtnActiveCyan : {}),
                                                }}
                                                onClick={() => patchControl(cardKey, c.maxWorkers, { pair: "treasury_soe", dir: "in" })}
                                            >
                                                {t("SOE:PAIR_TREASURY_SOE", "Treasury <-> SOE")}
                                            </button>
                                            <button
                                                style={{
                                                    ...styles.dirBtn,
                                                    ...(ctrl.pair === "soe_company" ? styles.dirBtnActivePink : {}),
                                                }}
                                                disabled={!c.hasCompany}
                                                onClick={() => patchControl(cardKey, c.maxWorkers, { pair: "soe_company", dir: "in" })}
                                            >
                                                {t("SOE:PAIR_SOE_COMPANY", "SOE <-> Company")}
                                            </button>
                                        </div>

                                        <div style={styles.dirSwitchRow}>
                                            <button
                                                style={{
                                                    ...styles.dirBtnSmall,
                                                    ...(ctrl.dir === "in" ? styles.dirBtnSmallActive : {}),
                                                }}
                                                onClick={() => patchControl(cardKey, c.maxWorkers, { dir: "in" })}
                                            >
                                                {ctrl.pair === "treasury_soe"
                                                    ? t("SOE:TREASURY_TO_SOE", "Inject from treasury")
                                                    : t("SOE:COMPANY_TO_SOE", "Move to SOE")}
                                            </button>
                                            <button
                                                style={{
                                                    ...styles.dirBtnSmall,
                                                    ...(ctrl.dir === "out" ? styles.dirBtnSmallActive : {}),
                                                }}
                                                onClick={() => patchControl(cardKey, c.maxWorkers, { dir: "out" })}
                                            >
                                                {ctrl.pair === "treasury_soe"
                                                    ? t("SOE:SOE_TO_TREASURY", "Extract to treasury")
                                                    : t("SOE:SOE_TO_COMPANY", "Move to company")}
                                            </button>
                                        </div>

                                        <SoeTransferSlider
                                            available={pairAvailable}
                                            valueText={ctrl.amountText}
                                            onChangeText={(txt) => patchControl(cardKey, c.maxWorkers, { amountText: txt })}
                                            placeholder={t("SOE:ACCOUNT_TRANSFER_AMT", "Transfer amount")}
                                            maxLabel={pairMaxLabel}
                                            disabled={ctrl.pair === "soe_company" && !c.hasCompany}
                                        />

                                        <div style={styles.actionRow}>
                                            <button
                                                style={styles.gradientPrimary}
                                                disabled={!validPairAmount || String(pairAvailable) === "0"}
                                                onClick={() =>
                                                    validPairAmount && trigger(GROUP, triggerEvent, building, validPairAmount)
                                                }
                                            >
                                                {actionBtnLabel}
                                            </button>
                                            <button
                                                style={styles.dangerButton}
                                                onClick={() => trigger(GROUP, "revert", building)}
                                            >
                                                {t("SOE:REVERT", "Privatize")}
                                            </button>
                                        </div>
                                    </div>
                                </div>
                            );
                        })}
                    </>
                )}

                {tab === "policies" && (
                    <>
                        <SectionTitle>{t("SOE:POLICY_SECTION", "Citywide SOE Policies")}</SectionTitle>

                        <div style={styles.glassCard}>
                            <div style={styles.policyHeader}>
                                <span style={styles.policyTitle}>
                                    {t("SOE:POLICY_MIN_WAGE_HDR", "Minimum Monthly Wage Floor")}
                                </span>
                                <span style={styles.minWageValue}>{formatMoney(minWage)}</span>
                            </div>
                            <div style={styles.policyDesc}>
                                {t("SOE:POLICY_MIN_WAGE_DESC", "Top up every SOE employee's household income when vanilla wage is below this floor.")}
                            </div>
                            <SoeTransferSlider
                                available={10000}
                                valueText={minWageText}
                                onChangeText={setMinWageText}
                                placeholder="0-10000"
                                maxLabel="Max"
                                accentGradient="linear-gradient(90deg, #f59e0b 0%, #f472b6 50%, #6366f1 100%)"
                            />
                            <div style={styles.actionRow}>
                                <button
                                    style={styles.gradientWarm}
                                    onClick={() => {
                                        const v = Number(minWageText.replace(/[^\d]/g, ""));
                                        if (Number.isFinite(v)) {
                                            trigger(GROUP, "setMinWage", Math.min(10000, Math.max(0, Math.round(v))));
                                        }
                                    }}
                                >
                                    {t("SOE:APPLY_WORKERS", "Apply")}
                                </button>
                            </div>
                        </div>

                        {POLICY_DEFS.map((p) => {
                            const active = hasFlag(policyFlags, p.flag);
                            return (
                                <div
                                    key={p.flag}
                                    style={{
                                        ...styles.policyCard,
                                        borderColor: active ? p.accent : "rgba(148, 163, 184, 0.22)",
                                        background: active ? "rgba(30, 41, 59, 0.85)" : "rgba(15, 23, 42, 0.5)",
                                    }}
                                >
                                    <div style={styles.policyHeader}>
                                        <span style={{ ...styles.policyTitle, color: active ? p.accent : "#cbd5e1" }}>
                                            {t(p.titleKey, p.titleFallback)}
                                        </span>
                                        <button
                                            style={{
                                                ...styles.togglePill,
                                                background: active ? p.accent : "rgba(100, 116, 139, 0.35)",
                                                color: active ? "#0b1120" : "#cbd5e1",
                                            }}
                                            onClick={() => trigger(GROUP, "setPolicyFlag", p.flag, !active)}
                                        >
                                            {active ? "ON" : "OFF"}
                                        </button>
                                    </div>
                                    <div style={styles.policyDesc}>{t(p.descKey, p.descFallback)}</div>
                                </div>
                            );
                        })}
                    </>
                )}

                {tab === "report" && (
                    <div style={styles.glassCard}>
                        <Row label={t("SOE:LIFETIME_REMITTED", "Total remitted")} value={formatMoney(remitted)} strong />
                        <Row label={t("SOE:LIFETIME_SUBSIDY", "Total subsidy")} value={formatMoney(subsidy)} strong />
                        <Row label={t("SOE:LIFETIME_IN", "Total deposited")} value={formatMoney(lifeIn)} />
                        <Row label={t("SOE:LIFETIME_OUT", "Total withdrawn")} value={formatMoney(lifeOut)} />
                        <Row label={t("SOE:TOTAL_ASSETS", "Total enterprise assets")} value={formatMoney(totalAssets)} />
                        <Row label={t("SOE:COMPANY_COUNT", "Enterprise count")} value={String(companyCount)} />
                        <Row label={t("SOE:KPI_PROTECTED", "SOE workers")} value={String(totalProtected)} />
                        <Row label={t("SOE:KPI_UNEMPLOYED", "Unemployed pool")} value={String(unemployedCount)} />
                        <div style={styles.note}>
                            {t("SOE:REPORT_NOTE", "Note: Reports track cumulative totals from v0.1.")}
                        </div>
                        <div style={styles.note}>
                            {t("SOE:ACCOUNTING_NOTE", "Ledger figures (not cash in game)")}
                        </div>
                    </div>
                )}
            </div>
        </div>
    );
};

const KpiCard: React.FC<{ label: string; value: string; accent: string }> = ({ label, value, accent }) => (
    <div style={{ ...styles.kpiCard, borderTop: `2px solid ${accent}` }}>
        <div style={styles.kpiLabel}>{label}</div>
        <div style={{ ...styles.kpiValue, color: accent }}>{value}</div>
    </div>
);

const TabButton: React.FC<{
    id: Tab;
    label: string;
    active: Tab;
    onClick: (t: Tab) => void;
}> = ({ id, label, active, onClick }) => (
    <button
        style={{ ...styles.tab, ...(active === id ? styles.tabActive : {}) }}
        onClick={() => onClick(id)}
    >
        {label}
    </button>
);

const Row: React.FC<{ label: string; value: string; strong?: boolean; valueColor?: string }> = ({
    label,
    value,
    strong,
    valueColor,
}) => (
    <div style={styles.row}>
        <span style={styles.rowLabel}>{label}</span>
        <span
            style={{
                ...styles.rowValue,
                ...(strong ? styles.rowValueStrong : {}),
                ...(valueColor ? { color: valueColor } : {}),
            }}
        >
            {value}
        </span>
    </div>
);

const SectionTitle: React.FC<{ children: React.ReactNode }> = ({ children }) => (
    <div style={styles.sectionTitle}>{children}</div>
);

const border = "1px solid rgba(148, 163, 184, 0.24)";

const styles: Record<string, React.CSSProperties> = {
    panel: {
        position: "fixed",
        top: 64,
        right: 16,
        width: 560,
        maxHeight: "82vh",
        display: "flex",
        flexDirection: "column",
        background: "rgba(13, 19, 30, 0.95)",
        border: "1px solid rgba(99, 102, 241, 0.42)",
        borderRadius: 12,
        color: "#eef4fc",
        fontFamily: "inherit",
        fontSize: 13,
        zIndex: 9001,
        pointerEvents: "auto",
        boxShadow: "0 16px 46px rgba(0, 0, 0, 0.72)",
        overflow: "hidden",
    },
    neonTopBar: {
        width: "100%",
        height: 4,
        backgroundImage: "linear-gradient(90deg, #00e5ff 0%, #6366f1 35%, #ec4899 70%, #f59e0b 100%)",
    },
    header: {
        display: "flex",
        alignItems: "center",
        justifyContent: "space-between",
        padding: "12px 16px",
        borderBottom: border,
        background: "rgba(22, 32, 48, 0.72)",
    },
    headerTitleWrap: {
        display: "flex",
        alignItems: "center",
        gap: 8,
    },
    title: { fontSize: 16, fontWeight: 700, color: "#f8fafc" },
    versionBadge: {
        padding: "2px 8px",
        borderRadius: 999,
        fontSize: 11,
        fontWeight: 600,
        color: "#e0f2fe",
        background: "rgba(56, 189, 248, 0.22)",
        border: "1px solid rgba(56, 189, 248, 0.45)",
    },
    close: {
        background: "rgba(148, 163, 184, 0.14)",
        border: "none",
        borderRadius: 6,
        color: "#cbd5e1",
        fontSize: 18,
        width: 28,
        height: 28,
        cursor: "pointer",
        lineHeight: 1,
    },
    kpiBar: {
        display: "flex",
        flexDirection: "row",
        gap: 8,
        padding: "10px 14px",
        borderBottom: border,
        background: "rgba(10, 15, 25, 0.65)",
    },
    kpiCard: {
        flex: 1,
        padding: "6px 8px",
        borderRadius: 8,
        background: "rgba(30, 41, 59, 0.58)",
        border: "1px solid rgba(148, 163, 184, 0.16)",
        display: "flex",
        flexDirection: "column",
        gap: 3,
    },
    kpiLabel: { fontSize: 11, color: "#94a3b8" },
    kpiValue: { fontSize: 13, fontWeight: 700 },
    tabs: { display: "flex", flexDirection: "row", borderBottom: border, background: "rgba(15, 23, 42, 0.75)" },
    tab: {
        flex: 1,
        padding: "10px 8px",
        background: "transparent",
        border: "none",
        borderBottom: "2px solid transparent",
        color: "#94a3b8",
        cursor: "pointer",
        fontSize: 13,
        fontWeight: 600,
    },
    tabActive: {
        color: "#38bdf8",
        borderBottom: "2px solid #38bdf8",
        background: "rgba(56, 189, 248, 0.08)",
    },
    body: {
        padding: 14,
        overflowY: "auto",
        display: "flex",
        flexDirection: "column",
        gap: 8,
    },
    glassCard: {
        padding: 12,
        borderRadius: 10,
        background: "rgba(30, 41, 59, 0.45)",
        border: "1px solid rgba(148, 163, 184, 0.22)",
        display: "flex",
        flexDirection: "column",
        gap: 6,
    },
    subBox: {
        marginTop: 8,
        padding: 10,
        borderRadius: 8,
        background: "rgba(15, 23, 42, 0.62)",
        border: "1px solid rgba(99, 102, 241, 0.25)",
        display: "flex",
        flexDirection: "column",
        gap: 6,
    },
    subBoxTitle: {
        fontSize: 12,
        fontWeight: 600,
        color: "#a5b4fc",
    },
    dirSwitchRow: {
        display: "flex",
        flexDirection: "row",
        gap: 8,
    },
    dirBtn: {
        flex: 1,
        padding: "7px 8px",
        borderRadius: 7,
        background: "rgba(15, 23, 42, 0.7)",
        border: "1px solid rgba(148, 163, 184, 0.25)",
        color: "#94a3b8",
        fontSize: 12,
        fontWeight: 600,
        cursor: "pointer",
    },
    dirBtnActiveCyan: {
        background: "rgba(56, 189, 248, 0.2)",
        border: "1px solid #38bdf8",
        color: "#e0f2fe",
    },
    dirBtnActivePink: {
        background: "rgba(236, 72, 153, 0.2)",
        border: "1px solid #f472b6",
        color: "#fce7f3",
    },
    dirBtnSmall: {
        flex: 1,
        padding: "5px 6px",
        borderRadius: 6,
        background: "rgba(30, 41, 59, 0.55)",
        border: "1px solid rgba(148, 163, 184, 0.2)",
        color: "#94a3b8",
        fontSize: 11,
        cursor: "pointer",
    },
    dirBtnSmallActive: {
        background: "rgba(99, 102, 241, 0.28)",
        border: "1px solid #818cf8",
        color: "#eef2ff",
        fontWeight: 600,
    },
    row: {
        display: "flex",
        flexDirection: "row",
        justifyContent: "space-between",
        padding: "5px 0",
        borderBottom: "1px solid rgba(148, 163, 184, 0.12)",
    },
    rowLabel: { color: "#94a3b8" },
    rowValue: { color: "#f1f5f9", fontWeight: 500 },
    rowValueStrong: { color: "#38bdf8", fontWeight: 700, fontSize: 14 },
    actionRow: { display: "flex", flexDirection: "row", gap: 8, marginTop: 8 },
    gradientPrimary: {
        flex: 1,
        padding: "8px 12px",
        backgroundImage: "linear-gradient(90deg, #0284c7 0%, #6366f1 100%)",
        border: "none",
        borderRadius: 7,
        color: "#ffffff",
        cursor: "pointer",
        fontSize: 13,
        fontWeight: 600,
    },
    gradientWarm: {
        flex: 1,
        padding: "8px 12px",
        backgroundImage: "linear-gradient(90deg, #ec4899 0%, #f59e0b 100%)",
        border: "none",
        borderRadius: 7,
        color: "#ffffff",
        cursor: "pointer",
        fontSize: 13,
        fontWeight: 600,
    },
    smallButton: {
        padding: "6px 12px",
        background: "rgba(56, 189, 248, 0.18)",
        border: "1px solid rgba(56, 189, 248, 0.4)",
        borderRadius: 6,
        color: "#e0f2fe",
        cursor: "pointer",
        fontSize: 12,
        fontWeight: 600,
    },
    dangerButton: {
        padding: "6px 12px",
        background: "rgba(244, 63, 94, 0.18)",
        border: "1px solid rgba(244, 63, 94, 0.45)",
        borderRadius: 6,
        color: "#fecdd3",
        cursor: "pointer",
        fontSize: 12,
        fontWeight: 600,
    },
    pendingBox: {
        display: "flex",
        flexDirection: "row",
        justifyContent: "space-between",
        alignItems: "center",
        padding: "8px 12px",
        background: "rgba(245, 158, 11, 0.16)",
        border: "1px solid rgba(245, 158, 11, 0.45)",
        borderRadius: 8,
        color: "#fde68a",
    },
    noticeBox: {
        padding: "8px 12px",
        background: "rgba(148, 163, 184, 0.16)",
        border: "1px solid rgba(148, 163, 184, 0.45)",
        borderRadius: 8,
        color: "#e2e8f0",
        fontSize: 12,
    },
    warn: {
        padding: "8px 12px",
        background: "rgba(244, 63, 94, 0.18)",
        border: "1px solid rgba(244, 63, 94, 0.45)",
        borderRadius: 8,
        color: "#fecdd3",
    },
    switchRow: {
        display: "flex",
        flexDirection: "row",
        justifyContent: "space-between",
        gap: 12,
        padding: "6px 4px",
    },
    switchLabel: { display: "flex", flexDirection: "row", alignItems: "center", gap: 6, color: "#cbd5e1", fontSize: 12 },
    sectionTitle: {
        marginTop: 6,
        marginBottom: 4,
        color: "#38bdf8",
        fontSize: 12,
        fontWeight: 700,
        letterSpacing: 0.6,
    },
    ledgerList: { display: "flex", flexDirection: "column", gap: 4 },
    ledgerRow: {
        display: "flex",
        flexDirection: "row",
        alignItems: "center",
        justifyContent: "space-between",
        gap: 8,
        padding: "5px 8px",
        borderRadius: 6,
        background: "rgba(15, 23, 42, 0.55)",
        fontSize: 12,
    },
    ledgerKind: { flex: 1, color: "#cbd5e1" },
    ledgerAmount: { width: 115, textAlign: "right", fontWeight: 600 },
    ledgerBalance: { width: 115, textAlign: "right", color: "#94a3b8" },
    selectedCard: {
        padding: 12,
        background: "rgba(56, 189, 248, 0.12)",
        border: "1px solid rgba(56, 189, 248, 0.42)",
        borderRadius: 10,
    },
    companyCard: {
        padding: 12,
        background: "rgba(30, 41, 59, 0.45)",
        border: "1px solid rgba(148, 163, 184, 0.24)",
        borderRadius: 10,
    },
    companyHead: {
        display: "flex",
        flexDirection: "row",
        justifyContent: "space-between",
        alignItems: "center",
        marginBottom: 6,
        fontWeight: 700,
    },
    headLeft: {
        display: "flex",
        flexDirection: "row",
        alignItems: "center",
        gap: 8,
    },
    protectedPill: {
        padding: "1px 7px",
        borderRadius: 999,
        fontSize: 10,
        fontWeight: 700,
        color: "#ecfeff",
        background: "rgba(14, 165, 233, 0.35)",
        border: "1px solid rgba(56, 189, 248, 0.6)",
    },
    policyCard: {
        padding: 12,
        borderRadius: 10,
        border: "1px solid rgba(148, 163, 184, 0.24)",
        display: "flex",
        flexDirection: "column",
        gap: 6,
    },
    policyHeader: {
        display: "flex",
        flexDirection: "row",
        justifyContent: "space-between",
        alignItems: "center",
    },
    policyTitle: { fontSize: 14, fontWeight: 700, color: "#f8fafc" },
    policyDesc: { fontSize: 12, color: "#94a3b8", lineHeight: 1.45 },
    minWageValue: { fontSize: 15, fontWeight: 700, color: "#fbbf24" },
    togglePill: {
        padding: "4px 12px",
        borderRadius: 999,
        border: "none",
        fontSize: 11,
        fontWeight: 700,
        cursor: "pointer",
    },
    empty: { color: "#94a3b8", padding: "8px 4px", fontSize: 12 },
    note: { marginTop: 10, color: "#94a3b8", fontSize: 11, lineHeight: 1.5 },
};
