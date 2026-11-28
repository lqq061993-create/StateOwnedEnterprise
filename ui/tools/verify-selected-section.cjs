const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const { pathToFileURL } = require("node:url");
const React = require("react");
const { renderToStaticMarkup } = require("react-dom/server");

const modulePath = "game-ui/game/components/selected-info-panel/selected-info-sections/selected-info-sections.tsx";
const sectionName = "StateOwnedEnterprise.Systems.SoeSelectedInfoSection";
const defaultBundle = "../../dist/_ui_stage/Mods/StateOwnedEnterprise/StateOwnedEnterprise.mjs";

// Read the installed game's webpack export table so the test cannot mock
// components that the real cs2/ui module does not provide.
function getNativeUiExports(gameUi) {
    const binding = gameUi.match(/"cs2\/ui"\s*:\s*\{\s*value\s*:\s*([\w$]+)\s*\}/);
    assert(binding, "Missing cs2/ui binding in the game UI bundle");
    const name = binding[1].replace(/\$/g, "\\$");
    const table = gameUi.match(new RegExp("\\.d\\(" + name + ",\\{([^{}]+)\\}\\)"));
    assert(table, "Missing cs2/ui export table in the game UI bundle");
    return new Set(Array.from(table[1].matchAll(/([\w$]+)\s*:/g), ([, key]) => key));
}

async function main() {
    const [, , gameUiPath, bundlePath = path.resolve(__dirname, defaultBundle)] = process.argv;
    assert(gameUiPath, "Usage: node ui/tools/verify-selected-section.cjs <game UI index.js> [mod .mjs]");
    const gameUi = fs.readFileSync(gameUiPath, "utf8");
    assert(gameUi.includes(modulePath), "The selected info sections module is missing from the game UI");
    const nativeExports = getNativeUiExports(gameUi);
    const actions = [];
    const triggers = [];
    const testComponents = {
        Button({ children, onSelect }) {
            actions.push(onSelect);
            return React.createElement("button", null, children);
        },
        FloatingButton({ onSelect, selected }) {
            actions.push(onSelect);
            return React.createElement("button", { "data-selected": String(!!selected) }, "SOE");
        },
        Tooltip({ children }) {
            return children;
        },
        PanelSection({ children }) {
            return React.createElement("section", null, children);
        },
        PanelSectionRow({ left, right }) {
            return React.createElement("div", null, left, right);
        },
    };
    const csUi = Object.fromEntries(Object.entries(testComponents).filter(([name]) => nativeExports.has(name)));
    globalThis.window = {
        React,
        "cs2/api": {
            bindValue: (_group, _name, initial) => initial,
            useValue: (value) => value,
            trigger: (...args) => triggers.push(args),
        },
        "cs2/l10n": { useLocalization: () => ({ translate: () => undefined }) },
        "cs2/ui": csUi,
    };

    const bundleSource = fs.readFileSync(path.resolve(bundlePath), "utf8");
    assert(!/display\s*:\s*["']grid["']/.test(bundleSource), "Coherent UI does not support display: grid");

    const { default: register } = await import(pathToFileURL(path.resolve(bundlePath)).href);
    const originalSection = () => null;
    let SelectedSection;
    let TopLeftButton;
    register({
        append(target, component) {
            if (target === "GameTopLeft") TopLeftButton = component;
        },
        extend(target, exported, extendExport) {
            assert.equal(target, modulePath);
            assert.equal(exported, "selectedInfoSectionComponents");
            const sections = extendExport({ OriginalSection: originalSection });
            assert.equal(sections.OriginalSection, originalSection);
            SelectedSection = sections[sectionName];
        },
    });
    assert.equal(typeof SelectedSection, "function");
    assert.equal(typeof TopLeftButton, "function");
    assert(nativeExports.has("FloatingButton"), "FloatingButton export missing from game UI");
    assert(nativeExports.has("Tooltip"), "Tooltip export missing from game UI");
    const topLeftHtml = renderToStaticMarkup(React.createElement(TopLeftButton));
    assert.match(topLeftHtml, /<button/);
    actions.length = 0;

    const building = { index: 23, version: 2 };
    const props = {
        buildingIndex: building.index,
        buildingVersion: building.version,
        companyIndex: 49,
        companyVersion: 1,
        group: "StateOwnedEnterprise",
        tooltipKeys: [],
        tooltipTags: [],
        balance: "9223372036854775807",
        reserve: "450000",
        arrears: "123",
        dividendRate: 60,
        daysInLoss: 3,
        workerCount: 12,
        maxWorkers: 20,
        customMaxWorkers: 20,
        protectedCount: 12,
    };
    const renderSelection = (state) => renderToStaticMarkup(React.createElement(
        React.Fragment,
        null,
        React.createElement("nav", null, "Game HUD"),
        React.createElement(SelectedSection, { ...props, ...state }),
    ));

    const privateCompany = renderSelection({ isOwned: false, canConvert: true });
    assert.match(privateCompany, /Game HUD/);
    assert.match(privateCompany, /Private operating company/);
    assert.match(privateCompany, /<button>Nationalize<\/button>/);
    assert.equal(actions.length, 1);
    actions.pop()();
    assert.deepEqual(triggers.pop(), ["soe", "convert", building]);

    const ownedCompany = renderSelection({ isOwned: true, canConvert: false });
    assert.match(ownedCompany, /Game HUD/);
    assert.match(ownedCompany, /9,223,372,036,854,775,807/);
    assert.match(ownedCompany, /<button>Privatize<\/button>/);
    assert.equal(actions.length, 1);
    actions.pop()();
    assert.deepEqual(triggers.pop(), ["soe", "revert", building]);

    const ownedWithCash = renderSelection({ isOwned: true, canConvert: false, hasCompany: true, companyCash: 50000 });
    assert.match(ownedWithCash, /50,000/);
    assert.equal(actions.length, 3);
    actions[0]();
    assert.deepEqual(triggers.pop(), ["soe", "companyToSoe", building, "50000"]);
    actions[1]();
    assert.deepEqual(triggers.pop(), ["soe", "soeToCompany", building, "9223372036854775807"]);
    actions[2]();
    assert.deepEqual(triggers.pop(), ["soe", "revert", building]);
    actions.length = 0;

    const readOnlyCompany = renderSelection({ isOwned: false, canConvert: false });
    assert.match(readOnlyCompany, /Game HUD/);
    assert.doesNotMatch(readOnlyCompany, /<button>/);
    assert.equal(actions.length, 0);

    delete csUi.PanelSectionRow;
    assert.equal(renderSelection({ isOwned: true, canConvert: false }), "<nav>Game HUD</nav>");
    console.log("Company selection renders in all three states with the installed game's UI export contract.");
    console.log("Missing optional UI components leave the game HUD renderable.");
}

main().catch((error) => {
    console.error(error);
    process.exitCode = 1;
});
