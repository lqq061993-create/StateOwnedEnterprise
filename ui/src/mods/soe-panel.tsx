import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { trigger } from "cs2/api";
import { useLocalization } from "cs2/l10n";
import {
    autoRemit$,
    autoSubsidy$,
    cityMoney$,
    companiesJson$,
    companyCount$,
    enablePanelHotkey$,
    FLAG_IRON_RICE_BOWL,
    formatMoney,
    hasFlag,
    LEDGER_KIND_FALLBACK,
    ledgerJson$,
    lifetimeIn$,
    lifetimeOut$,
    lifetimeRemitted$,
    lifetimeSubsidy$,
    parseCompanies,
    parseLedger,
    parseSelectedBuilding,
    parseTransferAmount,
    pendingRemit$,
    selectedBuildingJson$,
    totalCompanyAssets$,
    transferPending$,
    transferRemaining$,
    treasuryBalance$,
    unlimitedMoney$,
    useValue,
} from "./soe-bindings";

const GROUP = "soe";

type Tab = "treasury" | "companies" | "report";

const QUICK_AMOUNTS = [10_000, 100_000, 1_000_000];

export const SoePanel: React.FC = () => {
    const { translate } = useLocalization();
    const t = useCallback((id: string, fallback: string) => translate(id) ?? fallback, [translate]);

    const [open, setOpen] = useState(false);
    const [tab, setTab] = useState<Tab>("treasury");
    const [amountText, setAmountText] = useState("100000");
    const [invalidAmount, setInvalidAmount] = useState(false);
    const amountInput = useRef<HTMLInputElement>(null);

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
    const transferRemaining = useValue(transferRemaining$);
    const unlimited = useValue(unlimitedMoney$);
    const companyCount = useValue(companyCount$);
    const totalAssets = useValue(totalCompanyAssets$);
    const companiesJson = useValue(companiesJson$);
    const ledgerJson = useValue(ledgerJson$);
    const selectedBuildingJson = useValue(selectedBuildingJson$);
    const enableHotkey = useValue(enablePanelHotkey$);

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
    }, [enableHotkey]);

    const companies = useMemo(() => parseCompanies(companiesJson), [companiesJson]);
    const ledger = useMemo(() => parseLedger(ledgerJson), [ledgerJson]);
    const selectedBuilding = useMemo(
        () => parseSelectedBuilding(selectedBuildingJson),
        [selectedBuildingJson]
    );

    const changeAmount = (text: string) => {
        setAmountText(text);
        setInvalidAmount(false);
    };

    const requestTransfer = (direction: "deposit" | "withdraw") => {
        const amount = parseTransferAmount(amountText);
        if (amount === null) {
            setInvalidAmount(true);
            amountInput.current?.focus();
            return;
        }
        trigger(GROUP, direction, amount);
    };

    if (!open) {
        return (
            <button
                style={styles.fab}
                onClick={() => setOpen(true)}
                title={t("SOE:PANEL_TITLE", "State-Owned Enterprises")}
            >
                {t("SOE:FAB_LABEL", "SOE")}
            </button>
        );
    }

    return (
        <div style={styles.panel}>
            <div style={styles.header}>
                <span style={styles.title}>{t("SOE:PANEL_TITLE", "State-Owned Enterprises")}</span>
                <button style={styles.close} onClick={() => setOpen(false)}>×</button>
            </div>

            <div style={styles.tabs}>
                <TabButton
                    id="treasury"
                    label={t("SOE:TAB_TREASURY", "Treasury")}
                    active={tab}
                    onClick={setTab}
                />
                <TabButton
                    id="companies"
                    label={`${t("SOE:TAB_COMPANIES", "Enterprises")} (${companyCount})`}
                    active={tab}
                    onClick={setTab}
                />
                <TabButton
                    id="report"
                    label={t("SOE:TAB_REPORT", "Report")}
                    active={tab}
                    onClick={setTab}
                />
            </div>

            <div style={styles.body}>
                {tab === "treasury" && (
                    <>
                        {unlimited && (
                            <div style={styles.warn}>
                                {t("SOE:UNLIMITED_REFUSED", "Unlimited money: transfers off")}
                            </div>
                        )}
                        <Row label={t("SOE:TREASURY_BALANCE", "Treasury balance")} value={formatMoney(balance)} strong />
                        <Row label={t("SOE:CITY_MONEY", "City funds")} value={formatMoney(money)} />
                        {pendingRemit !== "0" && (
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

                        <div style={styles.inputRow}>
                            <label htmlFor="soe-transfer-amount">{t("SOE:AMOUNT", "Amount")}</label>
                            <input
                                id="soe-transfer-amount"
                                ref={amountInput}
                                type="text"
                                inputMode="numeric"
                                aria-invalid={invalidAmount || undefined}
                                aria-describedby={invalidAmount ? "soe-amount-error" : undefined}
                                style={styles.input}
                                value={amountText}
                                onChange={(e) => changeAmount(e.target.value)}
                            />
                            {QUICK_AMOUNTS.map((q) => (
                                <button
                                    key={q}
                                    style={styles.chip}
                                    onClick={() => changeAmount(String(q))}
                                >
                                    {formatMoney(q)}
                                </button>
                            ))}
                            <button
                                style={styles.chip}
                                disabled={money <= 0}
                                onClick={() => changeAmount(String(money))}
                            >
                                {t("SOE:ALL_CITY", "All city")}
                            </button>
                            <button
                                style={styles.chip}
                                disabled={balance === "0"}
                                onClick={() => changeAmount(balance)}
                            >
                                {t("SOE:ALL_TREASURY", "All treasury")}
                            </button>
                        </div>
                        {invalidAmount && (
                            <div id="soe-amount-error" role="alert" style={styles.warn}>
                                {t("SOE:INVALID_AMOUNT", "Enter a whole number from 1 to 9,223,372,036,854,775,807.")}
                            </div>
                        )}

                        <div style={styles.actionRow}>
                            <button
                                style={styles.primary}
                                disabled={unlimited || money <= 0}
                                onClick={() => requestTransfer("deposit")}
                            >
                                {t("SOE:DEPOSIT", "Deposit")}
                            </button>
                            <button
                                style={styles.secondary}
                                disabled={unlimited || balance === "0"}
                                onClick={() => requestTransfer("withdraw")}
                            >
                                {t("SOE:WITHDRAW", "Withdraw")}
                            </button>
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
                                const outgoing = row.amount.startsWith("-");
                                return (
                                    <div key={i} style={styles.ledgerRow}>
                                        <span style={styles.ledgerKind}>
                                            [{scopeLabel}] {kindLabel}
                                        </span>
                                        <span
                                            style={{
                                                ...styles.ledgerAmount,
                                                color: outgoing ? "#e08585" : "#7ddc7d",
                                            }}
                                        >
                                            {outgoing ? "" : "+"}{formatMoney(row.amount)}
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
                                    <span style={{ color: selectedBuilding.isOwned ? "#7fc4ff" : "#9fb3c8" }}>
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
                                                style={styles.primary}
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
                            const building = { index: c.building, version: c.version };
                            const hasArrears = c.arrears !== "0";
                            const isLoss = c.lastProfit.startsWith("-");
                            return (
                                <div key={`${c.building}:${c.version}`} style={styles.companyCard}>
                                    <div style={styles.companyHead}>
                                        <span>{t("SOE:BUILDING_PREFIX", "Building #")}{c.building}</span>
                                        <span
                                            style={{
                                                color: hasArrears ? "#e08585" : "#9fd4a0",
                                            }}
                                        >
                                            {hasArrears
                                                ? `${t("SOE:ARREARS", "Arrears")} ${formatMoney(c.arrears)}`
                                                : t("SOE:STATUS_NORMAL", "Healthy")}
                                        </span>
                                    </div>
                                    <Row
                                        label={t("SOE:BALANCE_RESERVE", "Balance / 30d reserve")}
                                        value={`${formatMoney(c.balance)} / ${formatMoney(c.reserve)}`}
                                    />
                                    <Row
                                        label={t("SOE:LAST_PROFIT", "Last profit/loss")}
                                        value={`${!isLoss && c.lastProfit !== "0" ? "+" : ""}${formatMoney(c.lastProfit)}`}
                                        valueColor={isLoss ? "#e08585" : "#9fd4a0"}
                                    />
                                    <Row label={t("SOE:LIFETIME_REMITTED", "Total remitted")} value={formatMoney(c.remitted)} />
                                    <Row label={t("SOE:LIFETIME_SUBSIDY", "Total subsidy")} value={formatMoney(c.subsidy)} />
                                    <Row label={t("SOE:DIVIDEND_RATE", "Dividend rate")} value={`${c.dividendRate}%`} />
                                    <Row label={t("SOE:WAGE_MULTIPLIER", "Ledger wage multiplier")} value={`${(c.wageMultiplier / 100).toFixed(0)}%`} />
                                    <Row label={t("SOE:PROD_INTENSITY", "Ledger production intensity")} value={`${c.prodIntensity}%`} />
                                    {c.daysInLoss > 0 && (
                                        <Row
                                            label={t("SOE:DAYS_IN_LOSS", "Loss streak")}
                                            value={c.lossAlert
                                                ? `${c.daysInLoss} ${t("SOE:PERIOD_UNIT", "periods")} (${t("SOE:LOSS_ALERT", "prolonged loss")})`
                                                : `${c.daysInLoss} ${t("SOE:PERIOD_UNIT", "periods")}`}
                                            valueColor={c.lossAlert ? "#e08585" : undefined}
                                        />
                                    )}
                                    {hasFlag(c.flags, FLAG_IRON_RICE_BOWL) && (
                                        <Row
                                            label={t("SOE:SPECIAL_CLAUSE", "Policy")}
                                            value={t("SOE:IRON_RICE_BOWL", "Job guarantee flag")}
                                        />
                                    )}
                                    <div style={styles.actionRow}>
                                        <button
                                            style={styles.smallButton}
                                            onClick={() => trigger(GROUP, "revert", building)}
                                        >
                                            {t("SOE:REVERT", "Privatize")}
                                        </button>
                                    </div>
                                </div>
                            );
                        })}
                    </>
                )}

                {tab === "report" && (
                    <>
                        <Row label={t("SOE:LIFETIME_REMITTED", "Total remitted")} value={formatMoney(remitted)} strong />
                        <Row label={t("SOE:LIFETIME_SUBSIDY", "Total subsidy")} value={formatMoney(subsidy)} strong />
                        <Row label={t("SOE:LIFETIME_IN", "Total deposited")} value={formatMoney(lifeIn)} />
                        <Row label={t("SOE:LIFETIME_OUT", "Total withdrawn")} value={formatMoney(lifeOut)} />
                        <Row
                            label={t("SOE:TOTAL_ASSETS", "Total enterprise assets")}
                            value={formatMoney(totalAssets)}
                        />
                        <Row label={t("SOE:COMPANY_COUNT", "Enterprise count")} value={String(companyCount)} />
                        <div style={styles.note}>
                            {t("SOE:REPORT_NOTE", "Note: Reports track cumulative totals from v0.1.")}
                        </div>
                    </>
                )}
            </div>
        </div>
    );
};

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

const panelBg = "rgba(20, 26, 34, 0.96)";
const border = "1px solid rgba(120, 160, 200, 0.25)";

const styles: Record<string, React.CSSProperties> = {
    fab: {
        position: "fixed",
        right: 16,
        bottom: 120,
        width: 56,
        height: 56,
        borderRadius: "50%",
        background: "#2b6cb0",
        color: "#fff",
        border: "none",
        fontSize: 14,
        cursor: "pointer",
        zIndex: 9000,
        boxShadow: "0 4px 14px rgba(0,0,0,0.5)",
    },
    panel: {
        position: "fixed",
        right: 16,
        bottom: 16,
        width: 430,
        maxHeight: "76vh",
        display: "flex",
        flexDirection: "column",
        background: panelBg,
        border,
        borderRadius: 10,
        color: "#e6eef7",
        fontFamily: "inherit",
        fontSize: 13,
        zIndex: 9001,
        boxShadow: "0 10px 34px rgba(0,0,0,0.6)",
        overflow: "hidden",
    },
    header: {
        display: "flex",
        alignItems: "center",
        justifyContent: "space-between",
        padding: "10px 14px",
        borderBottom: border,
    },
    title: { fontSize: 15, fontWeight: 600 },
    close: {
        background: "transparent",
        border: "none",
        color: "#9fb3c8",
        fontSize: 20,
        cursor: "pointer",
        lineHeight: 1,
    },
    tabs: { display: "flex", borderBottom: border },
    tab: {
        flex: 1,
        padding: "8px 6px",
        background: "transparent",
        border: "none",
        borderBottom: "2px solid transparent",
        color: "#9fb3c8",
        cursor: "pointer",
        fontSize: 13,
    },
    tabActive: { color: "#7fc4ff", borderBottom: "2px solid #7fc4ff" },
    body: { padding: 12, overflowY: "auto" },
    row: {
        display: "flex",
        justifyContent: "space-between",
        padding: "5px 0",
        borderBottom: "1px solid rgba(120,160,200,0.09)",
    },
    rowLabel: { color: "#9fb3c8" },
    rowValue: { color: "#e6eef7" },
    rowValueStrong: { color: "#7fc4ff", fontWeight: 600, fontSize: 14 },
    inputRow: { display: "flex", gap: 6, marginTop: 10, flexWrap: "wrap", alignItems: "center" },
    input: {
        flex: 1,
        minWidth: 110,
        padding: "6px 8px",
        background: "rgba(0,0,0,0.35)",
        border,
        borderRadius: 5,
        color: "#e6eef7",
        fontSize: 13,
    },
    chip: {
        padding: "5px 9px",
        background: "rgba(80,130,180,0.22)",
        border,
        borderRadius: 5,
        color: "#cfe2f3",
        cursor: "pointer",
        fontSize: 12,
    },
    actionRow: { display: "flex", gap: 8, marginTop: 10 },
    primary: {
        flex: 1,
        padding: "8px 0",
        background: "#2b6cb0",
        border: "none",
        borderRadius: 5,
        color: "#fff",
        cursor: "pointer",
        fontSize: 13,
    },
    secondary: {
        flex: 1,
        padding: "8px 0",
        background: "rgba(80,130,180,0.22)",
        border,
        borderRadius: 5,
        color: "#cfe2f3",
        cursor: "pointer",
        fontSize: 13,
    },
    smallButton: {
        padding: "4px 10px",
        background: "rgba(80,130,180,0.25)",
        border,
        borderRadius: 5,
        color: "#cfe2f3",
        cursor: "pointer",
        fontSize: 12,
    },
    pendingBox: {
        display: "flex",
        justifyContent: "space-between",
        alignItems: "center",
        padding: "8px 10px",
        marginTop: 8,
        background: "rgba(200,160,60,0.15)",
        border: "1px solid rgba(200,160,60,0.35)",
        borderRadius: 5,
        color: "#e8d08a",
    },
    warn: {
        padding: "8px 10px",
        marginBottom: 8,
        background: "rgba(200,80,80,0.18)",
        border: "1px solid rgba(200,80,80,0.4)",
        borderRadius: 5,
        color: "#e8a0a0",
    },
    switchRow: { display: "flex", flexDirection: "column", gap: 6, marginTop: 12 },
    switchLabel: { display: "flex", alignItems: "center", gap: 6, color: "#9fb3c8" },
    sectionTitle: {
        marginTop: 14,
        marginBottom: 6,
        color: "#7fc4ff",
        fontSize: 12,
        letterSpacing: 0.5,
    },
    ledgerList: { display: "flex", flexDirection: "column", gap: 3 },
    ledgerRow: {
        display: "grid",
        gridTemplateColumns: "1fr 90px 90px",
        gap: 6,
        padding: "3px 0",
        fontSize: 12,
    },
    ledgerKind: { color: "#9fb3c8" },
    ledgerAmount: { textAlign: "right" },
    ledgerBalance: { textAlign: "right", color: "#7f93a8" },
    selectedCard: {
        padding: 10,
        marginBottom: 10,
        background: "rgba(43, 108, 176, 0.14)",
        border: "1px solid rgba(127, 196, 255, 0.35)",
        borderRadius: 6,
    },
    companyCard: {
        padding: 10,
        marginBottom: 8,
        background: "rgba(255,255,255,0.03)",
        border,
        borderRadius: 6,
    },
    companyHead: {
        display: "flex",
        justifyContent: "space-between",
        marginBottom: 6,
        fontWeight: 600,
    },
    empty: { color: "#7f93a8", padding: "8px 4px", fontSize: 12 },
    note: { marginTop: 12, color: "#7f93a8", fontSize: 11, lineHeight: 1.5 },
};
