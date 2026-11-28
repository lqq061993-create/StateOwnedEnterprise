import React from "react";
import { trigger } from "cs2/api";
import { useLocalization } from "cs2/l10n";
import { Button, PanelSection, PanelSectionRow } from "cs2/ui";
import { Entity } from "cs2/utils";
import { formatMoney } from "./soe-bindings";

const GROUP = "soe";

export interface SoeSelectedSectionProps {
    group: string;
    tooltipKeys: string[];
    tooltipTags: string[];
    building: Entity;
    company: Entity;
    isOwned: boolean;
    canConvert: boolean;
    hasCompany?: boolean;
    companyCash?: number;
    balance: string;
    reserve: string;
    arrears: string;
    dividendRate: number;
    daysInLoss: number;
}

export const SoeSelectedSection: React.FC<SoeSelectedSectionProps> = (props) => {
    const { translate } = useLocalization();
    const t = (id: string, fallback: string) => translate(id) ?? fallback;

    // Keep the game's selection panel renderable if its UI API changes.
    if (!Button || !PanelSection || !PanelSectionRow) return null;

    const companyCash = typeof props.companyCash === "number" ? props.companyCash : 0;
    const hasBalance = props.balance !== "0" && !props.balance.startsWith("-");

    return (
        <PanelSection disableFocus>
            <PanelSectionRow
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
                        left={t("SOE:ACCOUNT_BALANCE", "Account balance")}
                        right={formatMoney(props.balance)}
                        subRow
                    />
                    {props.hasCompany && (
                        <PanelSectionRow
                            left={t("SOE:COMPANY_CASH", "Company cash")}
                            right={formatMoney(companyCash)}
                            subRow
                        />
                    )}
                    <PanelSectionRow
                        left={t("SOE:RESERVE_30D", "30d reserve")}
                        right={formatMoney(props.reserve)}
                        subRow
                    />
                    <PanelSectionRow
                        left={t("SOE:DIVIDEND_RATE", "Dividend rate")}
                        right={`${props.dividendRate}%`}
                        subRow
                    />
                    {props.arrears !== "0" && (
                        <PanelSectionRow
                            left={t("SOE:ARREARS", "Arrears")}
                            right={formatMoney(props.arrears)}
                            subRow
                        />
                    )}
                    {props.daysInLoss > 0 && (
                        <PanelSectionRow
                            left={t("SOE:DAYS_IN_LOSS", "Loss streak")}
                            right={`${props.daysInLoss} ${t("SOE:PERIOD_UNIT", "periods")}`}
                            subRow
                        />
                    )}
                    {props.hasCompany && (
                        <PanelSectionRow
                            left={
                                <Button
                                    variant="default"
                                    disabled={companyCash <= 0}
                                    onSelect={() =>
                                        trigger(GROUP, "companyToSoe", props.building, String(Math.max(0, companyCash)))
                                    }
                                >
                                    {t("SOE:ALL_TO_SOE", "All -> SOE")}
                                </Button>
                            }
                            right={
                                <Button
                                    variant="default"
                                    disabled={!hasBalance}
                                    onSelect={() => trigger(GROUP, "soeToCompany", props.building, props.balance)}
                                >
                                    {t("SOE:ALL_TO_COMPANY", "All -> Company")}
                                </Button>
                            }
                        />
                    )}
                </>
            )}
            <PanelSectionRow
                right={
                    props.isOwned ? (
                        <Button
                            variant="default"
                            onSelect={() => trigger(GROUP, "revert", props.building)}
                        >
                            {t("SOE:REVERT", "Privatize")}
                        </Button>
                    ) : props.canConvert ? (
                        <Button
                            variant="primary"
                            onSelect={() => trigger(GROUP, "convert", props.building)}
                        >
                            {t("SOE:CONVERT", "Nationalize")}
                        </Button>
                    ) : null
                }
            />
        </PanelSection>
    );
};
