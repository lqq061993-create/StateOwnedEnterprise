import { bindValue, useValue } from "cs2/api";

const GROUP = "soe";

export const treasuryBalance$ = bindValue<number>(GROUP, "treasuryBalance", 0);
export const cityMoney$ = bindValue<number>(GROUP, "cityMoney", 0);
export const pendingRemit$ = bindValue<number>(GROUP, "pendingRemit", 0);
export const lifetimeRemitted$ = bindValue<number>(GROUP, "lifetimeRemitted", 0);
export const lifetimeSubsidy$ = bindValue<number>(GROUP, "lifetimeSubsidy", 0);
export const lifetimeIn$ = bindValue<number>(GROUP, "lifetimeIn", 0);
export const lifetimeOut$ = bindValue<number>(GROUP, "lifetimeOut", 0);
export const autoRemit$ = bindValue<boolean>(GROUP, "autoRemit", false);
export const autoSubsidy$ = bindValue<boolean>(GROUP, "autoSubsidy", true);
export const transferPending$ = bindValue<boolean>(GROUP, "transferPending", false);
export const transferRemaining$ = bindValue<number>(GROUP, "transferRemaining", 0);
export const unlimitedMoney$ = bindValue<boolean>(GROUP, "unlimitedMoney", false);
export const companyCount$ = bindValue<number>(GROUP, "companyCount", 0);
export const companiesJson$ = bindValue<string>(GROUP, "companiesJson", "[]");
export const ledgerJson$ = bindValue<string>(GROUP, "ledgerJson", "[]");
export const selectedBuildingJson$ = bindValue<string>(GROUP, "selectedBuildingJson", "null");
export const enablePanelHotkey$ = bindValue<boolean>(GROUP, "enablePanelHotkey", true);

export interface EntityRef {
    index: number;
    version: number;
}

export interface SelectedBuildingInfo {
    building: EntityRef;
    company: EntityRef;
    isOwned: boolean;
    canConvert: boolean;
    balance: number;
    reserve: number;
    arrears: number;
    dividendRate: number;
    daysInLoss: number;
}

export interface SoeCompany {
    building: number;
    version: number;
    company: number;
    companyVersion: number;
    balance: number;
    reserve: number;
    lastProfit: number;
    arrears: number;
    dividendRate: number;
    wageMultiplier: number;
    prodIntensity: number;
    daysInLoss: number;
    remitted: number;
    subsidy: number;
    flags: number;
}

export interface SoeLedgerRow {
    day: number;
    kind: number;
    scope: number;
    amount: number;
    balanceAfter: number;
}

export const LEDGER_KIND_FALLBACK: Record<number, string> = {
    1: "存入",
    2: "取出",
    3: "上缴",
    4: "补贴",
    5: "欠付",
    6: "补亏",
    7: "工资补差",
    8: "转为国企",
    9: "清理并回",
    10: "转回私营",
};

export function parseCompanies(json: string): SoeCompany[] {
    try {
        const parsed = JSON.parse(json);
        return Array.isArray(parsed) ? parsed : [];
    } catch {
        return [];
    }
}

export function parseLedger(json: string): SoeLedgerRow[] {
    try {
        const parsed = JSON.parse(json);
        return Array.isArray(parsed) ? parsed : [];
    } catch {
        return [];
    }
}

export function parseSelectedBuilding(json: string): SelectedBuildingInfo | null {
    try {
        const parsed = JSON.parse(json);
        if (!parsed || typeof parsed !== "object" || !parsed.building) return null;
        return parsed as SelectedBuildingInfo;
    } catch {
        return null;
    }
}

export const FLAG_IRON_RICE_BOWL = 1 << 0;
export const FLAG_AUTO_CUT_WAGE = 1 << 6;
export const FLAG_AUTO_CUT_PRODUCTION = 1 << 7;

export function hasFlag(flags: number, flag: number): boolean {
    return (flags & flag) !== 0;
}

export function formatMoney(amount: number): string {
    const abs = Math.abs(amount);
    const sign = amount < 0 ? "-" : "";
    if (abs < 10000) return `${sign}${abs}`;
    if (abs < 100000000) return `${sign}${(abs / 10000).toFixed(2)}万`;
    if (abs < 1000000000000) return `${sign}${(abs / 100000000).toFixed(2)}亿`;
    return `${sign}${(abs / 1000000000000).toFixed(2)}万亿`;
}

export { useValue };
