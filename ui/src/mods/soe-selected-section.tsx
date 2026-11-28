import React from "react";
import { trigger } from "cs2/api";
import { useLocalization } from "cs2/l10n";
import { Button, PanelSection, PanelSectionRow } from "cs2/ui";
import { Entity } from "cs2/utils";
import { formatMoney, getFocusDisabled } from "./soe-bindings";

const GROUP = "soe";

export interface SoeSelectedSectionProps {
    group: string;
    tooltipKeys: string[];
    tooltipTags: string[];
    building?: Entity;
    company?: Entity;
    buildingIndex?: number;
    buildingVersion?: number;
    companyIndex?: number;
    companyVersion?: number;
    isOwned: boolean;
    canConvert: boolean;
    hasCompany?: boolean;
    companyCash?: number;
    balance: string;
    reserve: string;
    arrears: string;
    dividendRate: number;
    daysInLoss: number;
    workerCount?: number;
    maxWorkers?: number;
    customMaxWorkers?: number;
    protectedCount?: number;
}

export const SoeSelectedSection: React.FC<SoeSelectedSectionProps> = (props) => {
    const { translate } = useLocalization();
    const t = (id: string, fallback: string) => translate(id) ?? fallback;

    // Keep the game's selection panel renderable if its UI API changes.
    if (!Button || !PanelSection || !PanelSectionRow) return null;

    const buildingEntity: Entity = props.building
        ? { index: props.building.index, version: props.building.version }
        : { index: props.buildingIndex ?? 0, version: props.buildingVersion ?? 0 };

    const companyCash = typeof props.companyCash === "number" ? props.companyCash : 0;
    const hasBalance = props.balance !== "0" && !props.balance.startsWith("-");
    const workerCount = typeof props.workerCount === "number" ? props.workerCount : 0;
    const maxWorkers = typeof props.maxWorkers === "number" ? props.maxWorkers : 0;
    const protectedCount = typeof props.protectedCount === "number" ? props.protectedCount : 0;
    const focusDisabled = getFocusDisabled();
    const focusProp = focusDisabled ? { focusKey: focusDisabled } : {};

    return (
        <PanelSection disableFocus>
            <PanelSectionRow
                disableFocus
                left={t("SOE:SECTION_TITLE", "State-Owned Enterprise")}
                right={
                    props.isOwned
                        ? t("SOE:STATUS_SOE", "State-Owned Enterprise")
                        : t("SOE:STATUS_PRIVATE", "Private operating company")
                }
                uppercase
            />
            {props.isOwned && (
                <>
                    <PanelSectionRow
                        disableFocus
                        left={t("SOE:ACCOUNT_BALANCE", "Account balance")}
                        right={formatMoney(props.balance)}
                        subRow
                    />
                    {props.hasCompany && (
                        <PanelSectionRow
                            disableFocus
                            left={t("SOE:COMPANY_CASH", "Company cash")}
                            right={formatMoney(companyCash)}
                            subRow
                        />
                    )}
                    <PanelSectionRow
                        disableFocus
                        left={t("SOE:WORKERS_LABEL", "Employees (protected)")}
                        right={`${workerCount} / ${maxWorkers} (${protectedCount})`}
                        subRow
                    />
                    <PanelSectionRow
                        disableFocus
                        left={t("SOE:RESERVE_30D", "30d reserve")}
                        right={formatMoney(props.reserve)}
                        subRow
                    />
                    <PanelSectionRow
                        disableFocus
                        left={t("SOE:DIVIDEND_RATE", "Dividend rate")}
                        right={`${props.dividendRate}%`}
                        subRow
                    />
                    {props.arrears !== "0" && (
                        <PanelSectionRow
                            disableFocus
                            left={t("SOE:ARREARS", "Arrears")}
                            right={formatMoney(props.arrears)}
                            subRow
                        />
                    )}
                    {props.daysInLoss > 0 && (
                        <PanelSectionRow
                            disableFocus
                            left={t("SOE:DAYS_IN_LOSS", "Loss streak")}
                            right={`${props.daysInLoss} ${t("SOE:PERIOD_UNIT", "periods")}`}
                            subRow
                        />
                    )}
                    {props.hasCompany && (
                        <>
                            <PanelSectionRow
                                disableFocus
                                right={
                                    <Button
                                        {...focusProp}
                                        variant="default"
                                        disabled={companyCash <= 0}
                                        onSelect={() =>
                                            trigger(GROUP, "companyToSoe", buildingEntity, String(Math.max(0, companyCash)))
                                        }
                                    >
                                        {t("SOE:ALL_TO_SOE", "All -> SOE")}
                                    </Button>
                                }
                            />
                            <PanelSectionRow
                                disableFocus
                                right={
                                    <Button
                                        {...focusProp}
                                        variant="default"
                                        disabled={!hasBalance}
                                        onSelect={() => trigger(GROUP, "soeToCompany", buildingEntity, props.balance)}
                                    >
                                        {t("SOE:ALL_TO_COMPANY", "All -> Company")}
                                    </Button>
                                }
                            />
                        </>
                    )}
                </>
            )}
            <PanelSectionRow
                disableFocus
                right={
                    props.isOwned ? (
                        <Button
                            {...focusProp}
                            variant="default"
                            onSelect={() => trigger(GROUP, "revert", buildingEntity)}
                        >
                            {t("SOE:REVERT", "Privatize")}
                        </Button>
                    ) : props.canConvert ? (
                        <Button
                            {...focusProp}
                            variant="primary"
                            onSelect={() => trigger(GROUP, "convert", buildingEntity)}
                        >
                            {t("SOE:CONVERT", "Nationalize")}
                        </Button>
                    ) : null
                }
            />
        </PanelSection>
    );
};
