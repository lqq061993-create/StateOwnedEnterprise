import React, { useCallback, useMemo } from "react";
import { trigger } from "cs2/api";
import { useLocalization } from "cs2/l10n";
import {
    formatMoney,
    parseSelectedBuilding,
    selectedBuildingJson$,
    SelectedBuildingInfo,
    useValue,
} from "./soe-bindings";

const GROUP = "soe";

export interface SoeSelectedSectionProps {
    info?: SelectedBuildingInfo | null;
}

/**
 * 选中建筑/企业上下文悬浮卡（挂于 SelectedInfoPanel 外侧 Flex 容器，纯订阅 ValueBinding<string>）：
 * 彻底不参与原版 InfoSectionBase / RawValueBinding("selectedInfo.middleSections") 序列化，
 * 且不使用原版 PanelSectionRow 焦点树，从根本上避免 Cohtml TypeEnd 原生崩溃与 Button 焦点冲突。
 */
export const SoeSelectedSection: React.FC<SoeSelectedSectionProps> = ({ info: infoOverride }) => {
    const { translate } = useLocalization();
    const t = useCallback((id: string, fallback: string) => translate(id) ?? fallback, [translate]);
    const rawJson = useValue(selectedBuildingJson$);

    const info = useMemo(() => {
        if (infoOverride !== undefined) return infoOverride;
        return parseSelectedBuilding(rawJson);
    }, [infoOverride, rawJson]);

    if (!info) return null;

    const buildingEntity = { index: info.building.index, version: info.building.version };
    const companyCash = typeof info.companyCash === "number" ? info.companyCash : 0;
    const hasBalance = info.balance !== "0" && !info.balance.startsWith("-");
    const workerCount = typeof info.workerCount === "number" ? info.workerCount : 0;
    const maxWorkers = typeof info.maxWorkers === "number" ? info.maxWorkers : 0;
    const protectedCount = typeof info.protectedCount === "number" ? info.protectedCount : 0;

    return (
        <div style={cardStyles.card}>
            <div style={cardStyles.topAccent} />
            <div style={cardStyles.header}>
                <span style={cardStyles.title}>{t("SOE:SECTION_TITLE", "State-Owned Enterprise")}</span>
                <span
                    style={{
                        ...cardStyles.badge,
                        ...(info.isOwned ? cardStyles.badgeOwned : cardStyles.badgePrivate),
                    }}
                >
                    {info.isOwned
                        ? t("SOE:STATUS_SOE", "State-Owned Enterprise")
                        : t("SOE:STATUS_PRIVATE", "Private operating company")}
                </span>
            </div>

            {info.isOwned && (
                <div style={cardStyles.body}>
                    <StatRow label={t("SOE:ACCOUNT_BALANCE", "Account balance")} value={formatMoney(info.balance)} highlight />
                    {info.hasCompany && (
                        <StatRow label={t("SOE:COMPANY_CASH", "Company cash")} value={formatMoney(companyCash)} />
                    )}
                    <StatRow
                        label={t("SOE:WORKERS_LABEL", "Employees (protected)")}
                        value={`${workerCount} / ${maxWorkers} (${protectedCount})`}
                    />
                    <StatRow label={t("SOE:RESERVE_30D", "1-month reserve")} value={formatMoney(info.reserve)} />
                    <StatRow label={t("SOE:DIVIDEND_RATE", "Dividend rate")} value={`${info.dividendRate}%`} />
                    {info.arrears !== "0" && (
                        <StatRow label={t("SOE:ARREARS", "Arrears")} value={formatMoney(info.arrears)} warn />
                    )}
                    {info.daysInLoss > 0 && (
                        <StatRow
                            label={t("SOE:DAYS_IN_LOSS", "Loss streak")}
                            value={`${info.daysInLoss} ${t("SOE:PERIOD_UNIT", "periods")}`}
                            warn
                        />
                    )}
                </div>
            )}

            <div style={cardStyles.actions}>
                {info.isOwned && info.hasCompany && (
                    <div style={cardStyles.splitRow}>
                        <button
                            style={cardStyles.btnSecondary}
                            disabled={companyCash <= 0}
                            onClick={() => trigger(GROUP, "companyToSoe", buildingEntity, String(Math.max(0, companyCash)))}
                        >
                            {t("SOE:ALL_TO_SOE", "All -> SOE")}
                        </button>
                        <button
                            style={cardStyles.btnSecondary}
                            disabled={!hasBalance}
                            onClick={() => trigger(GROUP, "soeToCompany", buildingEntity, info.balance)}
                        >
                            {t("SOE:ALL_TO_COMPANY", "All -> Company")}
                        </button>
                    </div>
                )}

                {info.isOwned ? (
                    <button
                        style={cardStyles.btnDanger}
                        onClick={() => trigger(GROUP, "revert", buildingEntity)}
                    >
                        {t("SOE:REVERT", "Privatize")}
                    </button>
                ) : info.canConvert ? (
                    <button
                        style={cardStyles.btnPrimary}
                        onClick={() => trigger(GROUP, "convert", buildingEntity)}
                    >
                        {t("SOE:CONVERT", "Nationalize")}
                    </button>
                ) : null}
            </div>
        </div>
    );
};

const StatRow: React.FC<{ label: string; value: string; highlight?: boolean; warn?: boolean }> = ({
    label,
    value,
    highlight,
    warn,
}) => (
    <div style={cardStyles.row}>
        <span style={cardStyles.rowLabel}>{label}</span>
        <span
            style={{
                ...cardStyles.rowValue,
                color: warn ? "#fb7185" : highlight ? "#38bdf8" : "#f1f5f9",
            }}
        >
            {value}
        </span>
    </div>
);

const cardStyles: Record<string, React.CSSProperties> = {
    card: {
        width: "296rem",
        display: "flex",
        flexDirection: "column",
        background: "rgba(13, 19, 30, 0.94)",
        border: "1px solid rgba(99, 102, 241, 0.45)",
        borderRadius: "8rem",
        color: "#eef4fc",
        fontSize: "12rem",
        overflow: "hidden",
        pointerEvents: "auto",
        alignSelf: "flex-start",
        boxShadow: "0 10px 28px rgba(0, 0, 0, 0.55)",
    },
    topAccent: {
        width: "100%",
        height: "3rem",
        backgroundImage: "linear-gradient(90deg, #00e5ff 0%, #6366f1 50%, #ec4899 100%)",
    },
    header: {
        display: "flex",
        flexDirection: "row",
        alignItems: "center",
        justifyContent: "space-between",
        gap: "6rem",
        padding: "8rem 10rem",
        borderBottom: "1px solid rgba(148, 163, 184, 0.2)",
        background: "rgba(22, 32, 48, 0.72)",
    },
    title: {
        fontSize: "12rem",
        fontWeight: 700,
        color: "#f8fafc",
    },
    badge: {
        padding: "2rem 7rem",
        borderRadius: "999px",
        fontSize: "10rem",
        fontWeight: 600,
    },
    badgeOwned: {
        color: "#e0f2fe",
        background: "rgba(56, 189, 248, 0.24)",
        border: "1px solid rgba(56, 189, 248, 0.5)",
    },
    badgePrivate: {
        color: "#cbd5e1",
        background: "rgba(100, 116, 139, 0.28)",
        border: "1px solid rgba(148, 163, 184, 0.35)",
    },
    body: {
        display: "flex",
        flexDirection: "column",
        gap: "3rem",
        padding: "8rem 10rem",
    },
    row: {
        display: "flex",
        flexDirection: "row",
        justifyContent: "space-between",
        alignItems: "center",
        padding: "2rem 0",
        borderBottom: "1px solid rgba(148, 163, 184, 0.1)",
    },
    rowLabel: {
        color: "#94a3b8",
        fontSize: "11rem",
    },
    rowValue: {
        fontWeight: 600,
        fontSize: "12rem",
    },
    actions: {
        display: "flex",
        flexDirection: "column",
        gap: "6rem",
        padding: "6rem 10rem 10rem 10rem",
    },
    splitRow: {
        display: "flex",
        flexDirection: "row",
        gap: "6rem",
    },
    btnPrimary: {
        width: "100%",
        padding: "6rem 10rem",
        borderRadius: "5rem",
        border: "none",
        backgroundImage: "linear-gradient(90deg, #0284c7 0%, #6366f1 100%)",
        color: "#ffffff",
        fontSize: "12rem",
        fontWeight: 600,
        cursor: "pointer",
    },
    btnSecondary: {
        flex: 1,
        padding: "5rem 6rem",
        borderRadius: "5rem",
        border: "1px solid rgba(56, 189, 248, 0.42)",
        background: "rgba(56, 189, 248, 0.16)",
        color: "#e0f2fe",
        fontSize: "11rem",
        fontWeight: 600,
        cursor: "pointer",
    },
    btnDanger: {
        width: "100%",
        padding: "6rem 10rem",
        borderRadius: "5rem",
        border: "1px solid rgba(244, 63, 94, 0.45)",
        background: "rgba(244, 63, 94, 0.2)",
        color: "#fecdd3",
        fontSize: "12rem",
        fontWeight: 600,
        cursor: "pointer",
    },
};
