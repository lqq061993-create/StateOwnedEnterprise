import { ModRegistrar } from "cs2/modding";
import { setFocusDisabled } from "mods/soe-bindings";
import { SoePanel } from "mods/soe-panel";
import { SoeSelectedSection } from "mods/soe-selected-section";
import { SoeTopLeftButton } from "mods/soe-top-left";

const register: ModRegistrar = (moduleRegistry) => {
    try {
        const focusMod = moduleRegistry.registry?.get("game-ui/common/focus/focus-key.ts");
        if (focusMod && focusMod.FOCUS_DISABLED) {
            setFocusDisabled(focusMod.FOCUS_DISABLED);
        }
    } catch {
        // Optional focus symbol lookup
    }
    moduleRegistry.append("GameTopLeft", SoeTopLeftButton);
    moduleRegistry.append("Game", SoePanel);
    moduleRegistry.extend(
        "game-ui/game/components/selected-info-panel/selected-info-sections/selected-info-sections.tsx",
        "selectedInfoSectionComponents",
        ((componentList: Record<string, any>) => ({
            ...componentList,
            "StateOwnedEnterprise.Systems.SoeSelectedInfoSection": SoeSelectedSection,
        })) as any
    );
};

export default register;
