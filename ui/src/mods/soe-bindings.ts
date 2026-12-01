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
export const totalProtectedWorkers$ = bindValue<number>(GROUP, "totalProtectedWorkers", 0);
export const unemployedCount$ = bindValue<number>(GROUP, "unemployedCount", 0);
export const policyFlags$ = bindValue<number>(GROUP, "policyFlags", 7);
export const minWage$ = bindValue<number>(GROUP, "minWage", 2500);
export const companiesJson$ = bindValue<string>(GROUP, "companiesJson", "[]");
export const ledgerJson$ = bindValue<string>(GROUP, "ledgerJson", "[]");
export const selectedBuildingJson$ = bindValue<string>(GROUP, "selectedBuildingJson", "null");
export const enablePanelHotkey$ = bindValue<boolean>(GROUP, "enablePanelHotkey", true);
/** 面板标题栏版本号：由 C# 侧从 Mod.ModVersion 推送，避免 UI 里再写死一份。 */
export const modVersion$ = bindValue<string>(GROUP, "modVersion", "0.0.0");
/** 最近一次被中途放弃的转账说明（空串表示没有）。 */
export const transferNotice$ = bindValue<string>(GROUP, "transferNotice", "");

export const POLICY_IRON_RICE_BOWL = 1 << 0;
export const POLICY_HIRE_UNEMPLOYED = 1 << 1;
export const POLICY_MIN_WAGE = 1 << 2;
export const POLICY_EFFICIENCY_BOOST = 1 << 3;
export const POLICY_PRICE_CONCESSION = 1 << 4;
export const POLICY_CASHFLOW_BAILOUT = 1 << 5;

let focusDisabledSymbol: any = undefined;
export function setFocusDisabled(sym: any): void {
    focusDisabledSymbol = sym;
}
export function getFocusDisabled(): any {
    return focusDisabledSymbol;
}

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
    workerCount: number;
    maxWorkers: number;
    customMaxWorkers: number;
    protectedCount: number;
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
    workerCount: number;
    maxWorkers: number;
    customMaxWorkers: number;
    protectedCount: number;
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
    13: "国库注资国企",
    14: "国企提取入库",
    15: "转账已取消",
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

export function normalizeNonNegativeDecimal(value: string | number): string {
    const raw = String(value).trim();
    if (!raw || raw.startsWith("-")) return "0";
    const digits = raw.replace(/[^\d]/g, "").replace(/^0+/, "");
    return digits || "0";
}

/**
 * 纯十进制字符串乘法再除 1000（零精度丢失，不依赖 BigInt）。
 */
export function scaleDecimalByPermille(available: string | number, permille: number): string {
    const clean = normalizeNonNegativeDecimal(available);
    if (clean === "0" || permille <= 0) return "0";
    const p = Math.min(1000, Math.max(0, Math.round(permille)));
    if (p === 1000) return clean;

    let carry = 0;
    const out: number[] = [];
    for (let i = clean.length - 1; i >= 0; i--) {
        const prod = (clean.charCodeAt(i) - 48) * p + carry;
        out.push(prod % 10);
        carry = Math.floor(prod / 10);
    }
    while (carry > 0) {
        out.push(carry % 10);
        carry = Math.floor(carry / 10);
    }
    out.reverse();
    if (out.length <= 3) return "0";
    const sliced = out.slice(0, out.length - 3).join("").replace(/^0+/, "");
    return sliced || "0";
}

export function computePermille(part: string | number, total: string | number): number {
    const pNum = Number(normalizeNonNegativeDecimal(part));
    const tNum = Number(normalizeNonNegativeDecimal(total));
    if (!Number.isFinite(pNum) || !Number.isFinite(tNum) || tNum <= 0 || pNum <= 0) return 0;
    return Math.min(1000, Math.max(0, Math.round((pNum / tNum) * 1000)));
}

/**
 * 纯十进制字符串差值 max(0, a - b)，用于计算超出 30 天准备金的可提回上限。
 */
export function subtractNonNegativeDecimal(aVal: string | number, bVal: string | number): string {
    const a = normalizeNonNegativeDecimal(aVal);
    const b = normalizeNonNegativeDecimal(bVal);
    if (a.length < b.length || (a.length === b.length && a <= b)) return "0";

    let borrow = 0;
    const out: number[] = [];
    let i = a.length - 1;
    let j = b.length - 1;
    while (i >= 0) {
        let diff = (a.charCodeAt(i) - 48) - (j >= 0 ? b.charCodeAt(j) - 48 : 0) - borrow;
        if (diff < 0) {
            diff += 10;
            borrow = 1;
        } else {
            borrow = 0;
        }
        out.push(diff);
        i--;
        j--;
    }
    out.reverse();
    return out.join("").replace(/^0+/, "") || "0";
}

export function formatMoney(amount: string | number): string {
    return String(amount).replace(/\B(?=(\d{3})+(?!\d))/g, ",");
}

export { useValue };
