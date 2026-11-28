import { useEffect, useState } from "react";
import { bindValue, useValue } from "cs2/api";

const GROUP = "soe";

export const treasuryBalance$ = bindValue<string>(GROUP, "treasuryBalance", "0");
export const cityMoney$ = bindValue<number>(GROUP, "cityMoney", 0);
export const pendingRemit$ = bindValue<string>(GROUP, "pendingRemit", "0");
export const lifetimeRemitted$ = bindValue<string>(GROUP, "lifetimeRemitted", "0");
export const lifetimeSubsidy$ = bindValue<string>(GROUP, "lifetimeSubsidy", "0");
export const lifetimeIn$ = bindValue<string>(GROUP, "lifetimeIn", "0");
export const lifetimeOut$ = bindValue<string>(GROUP, "lifetimeOut", "0");
export const autoRemit$ = bindValue<boolean>(GROUP, "autoRemit", false);
export const autoSubsidy$ = bindValue<boolean>(GROUP, "autoSubsidy", true);
export const transferPending$ = bindValue<boolean>(GROUP, "transferPending", false);
export const transferRemaining$ = bindValue<string>(GROUP, "transferRemaining", "0");
export const unlimitedMoney$ = bindValue<boolean>(GROUP, "unlimitedMoney", false);
export const companyCount$ = bindValue<number>(GROUP, "companyCount", 0);
export const totalCompanyAssets$ = bindValue<string>(GROUP, "totalCompanyAssets", "0");
export const companiesJson$ = bindValue<string>(GROUP, "companiesJson", "[]");
export const ledgerJson$ = bindValue<string>(GROUP, "ledgerJson", "[]");
export const selectedBuildingJson$ = bindValue<string>(GROUP, "selectedBuildingJson", "null");
export const enablePanelHotkey$ = bindValue<boolean>(GROUP, "enablePanelHotkey", true);

let panelOpenState = false;
const panelOpenListeners = new Set<(open: boolean) => void>();

export function setPanelOpen(next: boolean | ((prev: boolean) => boolean)): void {
    const resolved = typeof next === "function" ? next(panelOpenState) : next;
    if (resolved === panelOpenState) return;
    panelOpenState = resolved;
    panelOpenListeners.forEach((listener) => listener(panelOpenState));
}

export function togglePanelOpen(): void {
    setPanelOpen((prev) => !prev);
}

export function usePanelOpen(): [boolean, (next: boolean | ((prev: boolean) => boolean)) => void] {
    const [open, setOpen] = useState(panelOpenState);
    useEffect(() => {
        setOpen(panelOpenState);
        const listener = (value: boolean) => setOpen(value);
        panelOpenListeners.add(listener);
        return () => {
            panelOpenListeners.delete(listener);
        };
    }, []);
    return [open, setPanelOpen];
}

export interface EntityRef {
    index: number;
    version: number;
}

export interface SelectedBuildingInfo {
    building: EntityRef;
    company: EntityRef;
    isOwned: boolean;
    canConvert: boolean;
    hasCompany: boolean;
    companyCash: number;
    balance: string;
    reserve: string;
    arrears: string;
    dividendRate: number;
    daysInLoss: number;
}

export interface SoeCompany {
    building: number;
    version: number;
    company: number;
    companyVersion: number;
    hasCompany: boolean;
    companyCash: number;
    balance: string;
    reserve: string;
    lastProfit: string;
    arrears: string;
    dividendRate: number;
    wageMultiplier: number;
    prodIntensity: number;
    daysInLoss: number;
    remitted: string;
    subsidy: string;
    lossAlert: boolean;
    flags: number;
}

export interface SoeLedgerRow {
    day: number;
    kind: number;
    scope: number;
    amount: string;
    balanceAfter: string;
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
    11: "公司转入国企",
    12: "国企拨付公司",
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

const MAX_TRANSFER_AMOUNT = "9223372036854775807";

export function parseTransferAmount(input: string): string | null {
    const text = input.trim();
    if (!/^(?:[0-9]+|[0-9]{1,3}(?:,[0-9]{3})+)$/.test(text)) return null;

    const digits = text.replace(/,/g, "").replace(/^0+/, "");
    if (!digits || digits.length > MAX_TRANSFER_AMOUNT.length) return null;
    if (digits.length === MAX_TRANSFER_AMOUNT.length && digits > MAX_TRANSFER_AMOUNT) return null;
    return digits;
}

export function formatMoney(amount: string | number): string {
    return String(amount).replace(/\B(?=(\d{3})+(?!\d))/g, ",");
}

export { useValue };
