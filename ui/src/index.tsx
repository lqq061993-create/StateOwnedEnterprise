import { ModRegistrar } from "cs2/modding";
import { SoePanel } from "mods/soe-panel";
import { SoeSelectedSection } from "mods/soe-selected-section";

const register: ModRegistrar = (moduleRegistry) => {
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
