import React, { useCallback } from "react";
import { useLocalization } from "cs2/l10n";
import { FloatingButton, Tooltip } from "cs2/ui";
import { togglePanelOpen, usePanelOpen } from "./soe-bindings";

export const SoeTopLeftButton: React.FC = () => {
    const { translate } = useLocalization();
    const t = useCallback((id: string, fallback: string) => translate(id) ?? fallback, [translate]);
    const [open] = usePanelOpen();

    const tip = t("SOE:TOPLEFT_TOOLTIP", "State-Owned Enterprises (Alt+E)");

    const btn = FloatingButton ? (
        <FloatingButton
            src="Media/Game/Icons/Economy.svg"
            selected={open}
            disableHint
            onSelect={togglePanelOpen}
        />
    ) : (
        <button
            style={fallbackStyle(open)}
            onClick={togglePanelOpen}
            title={tip}
        >
            {t("SOE:FAB_LABEL", "SOE")}
        </button>
    );

    return (
        <div style={slotWrapperStyle}>
            {Tooltip ? <Tooltip tooltip={tip}>{btn}</Tooltip> : btn}
        </div>
    );
};

const slotWrapperStyle: React.CSSProperties = {
    marginLeft: "6rem",
    display: "flex",
    alignItems: "center",
    pointerEvents: "auto",
};

const fallbackStyle = (active: boolean): React.CSSProperties => ({
    width: "40rem",
    height: "40rem",
    borderRadius: "6rem",
    background: active ? "#2b6cb0" : "rgba(24, 30, 38, 0.85)",
    color: "#ffffff",
    border: "1px solid rgba(127, 196, 255, 0.45)",
    fontSize: "12rem",
    fontWeight: 600,
    cursor: "pointer",
    pointerEvents: "auto",
});
