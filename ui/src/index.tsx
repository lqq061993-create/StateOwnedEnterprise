import React from "react";
import { ModRegistrar } from "cs2/modding";
import { SoePanel } from "mods/soe-panel";
import { SoeSelectedSection } from "mods/soe-selected-section";
import { SoeTopLeftButton } from "mods/soe-top-left";

const dockWrapperStyle: React.CSSProperties = {
    display: "flex",
    flexDirection: "row",
    alignItems: "flex-start",
    gap: "8rem",
    maxHeight: "100%",
    pointerEvents: "none",
};

const register: ModRegistrar = (moduleRegistry) => {
    moduleRegistry.append("GameTopLeft", SoeTopLeftButton);
    moduleRegistry.append("Game", SoePanel);
    moduleRegistry.extend(
        "game-ui/game/components/selected-info-panel/selected-info-panel.tsx",
        "SelectedInfoPanel",
        ((OriginalSelectedInfoPanel: React.ComponentType<any>) => {
            if (!OriginalSelectedInfoPanel) {
                return (() => null) as any;
            }
            return React.forwardRef<any, any>((props, ref) => (
                <div style={dockWrapperStyle}>
                    <OriginalSelectedInfoPanel ref={ref} {...props} />
                    <SoeSelectedSection />
                </div>
            ));
        }) as any
    );
};

export default register;
