import React from "react";
import { trigger } from "cs2/api";
import { useLocalization } from "cs2/l10n";
import { Button, InfoRow, InfoSection } from "cs2/ui";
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
    balance: number;
    reserve: number;
    arrears: number;
    dividendRate: number;
    daysInLoss: number;
}

export const SoeSelectedSection: React.FC<SoeSelectedSectionProps> = (props) => {
    const { translate } = useLocalization();
    const t = (id: string, fallback: string) => translate(id) ?? fallback;

    const targetEntity: Entity =
        props.company && (props.company.index > 0 || props.company.version > 0)
            ? { index: props.company.index, version: props.company.version }
            : { index: props.building.index, version: props.building.version };

    return (
        <InfoSection disableFocus>
            <InfoRow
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
                    <InfoRow
                        left={t("SOE:ACCOUNT_BALANCE", "Account balance")}
                        right={formatMoney(props.balance)}
                        subRow
                    />
                    <InfoRow
                        left={t("SOE:RESERVE_30D", "30d reserve")}
                        right={formatMoney(props.reserve)}
                        subRow
                    />
                    <InfoRow
                        left={t("SOE:DIVIDEND_RATE", "Dividend rate")}
                        right={`${props.dividendRate}%`}
                        subRow
                    />
                    {props.arrears > 0 && (
                        <InfoRow
                            left={t("SOE:ARREARS", "Arrears")}
                            right={formatMoney(props.arrears)}
                            subRow
                        />
                    )}
                    {props.daysInLoss > 0 && (
                        <InfoRow
                            left={t("SOE:DAYS_IN_LOSS", "Loss streak")}
                            right={`${props.daysInLoss} ${t("SOE:PERIOD_UNIT", "periods")}`}
                            subRow
                        />
                    )}
                </>
            )}
            <InfoRow
                right={
                    props.isOwned ? (
                        <Button
                            variant="default"
                            onSelect={() => trigger(GROUP, "revert", targetEntity)}
                        >
                            {t("SOE:REVERT", "Privatize")}
                        </Button>
                    ) : props.canConvert ? (
                        <Button
                            variant="primary"
                            onSelect={() => trigger(GROUP, "convert", targetEntity)}
                        >
                            {t("SOE:CONVERT", "Nationalize")}
                        </Button>
                    ) : null
                }
            />
        </InfoSection>
    );
};
