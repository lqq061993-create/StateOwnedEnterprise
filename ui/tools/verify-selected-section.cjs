const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const { pathToFileURL } = require("node:url");
const React = require("react");
const { renderToStaticMarkup } = require("react-dom/server");

const modulePath = "game-ui/game/components/selected-info-panel/selected-info-panel.tsx";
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
    assert(gameUi.includes(modulePath), "The SelectedInfoPanel module is missing from the game UI");
    assert(gameUi.includes("SelectedInfoPanel"), "SelectedInfoPanel export is missing from the game UI");
    const nativeExports = getNativeUiExports(gameUi);
    const triggers = [];
    const testComponents = {
        FloatingButton({ onSelect, selected }) {
            return React.createElement("button", { "data-selected": String(!!selected), onClick: onSelect }, "SOE");
        },
        Tooltip({ children }) {
            return children;
        },
    };
    const csUi = Object.fromEntries(Object.entries(testComponents).filter(([name]) => nativeExports.has(name)));
    let currentSelectedJson = "null";
    globalThis.window = {
        React,
        "cs2/api": {
            bindValue: (_group, name, initial) => (name === "selectedBuildingJson" ? "__SELECTED__" : initial),
            useValue: (value) => (value === "__SELECTED__" ? currentSelectedJson : value),
            trigger: (...args) => triggers.push(args),
        },
        "cs2/l10n": { useLocalization: () => ({ translate: () => undefined }) },
        "cs2/ui": csUi,
    };

    const bundleSource = fs.readFileSync(path.resolve(bundlePath), "utf8");
    assert(!/display\s*:\s*["']grid["']/.test(bundleSource), "Coherent UI does not support display: grid");
    assert(!bundleSource.includes("SoeSelectedInfoSection"), "Legacy InfoSectionBase hook must stay removed");

    const { default: register } = await import(pathToFileURL(path.resolve(bundlePath)).href);
    const OriginalSelectedInfoPanel = React.forwardRef((props, ref) =>
        React.createElement("section", { ref, "data-original": "true" }, props.children || "Game SelectedInfoPanel")
    );
    let WrappedSelectedPanel;
    let TopLeftButton;
    register({
        append(target, component) {
            if (target === "GameTopLeft") TopLeftButton = component;
        },
        extend(target, exported, extendExport) {
            assert.equal(target, modulePath);
            assert.equal(exported, "SelectedInfoPanel");
            WrappedSelectedPanel = extendExport(OriginalSelectedInfoPanel);
        },
    });
    assert(WrappedSelectedPanel, "SelectedInfoPanel extension was not registered");
    assert.equal(typeof TopLeftButton, "function");
    assert(nativeExports.has("FloatingButton"), "FloatingButton export missing from game UI");
    assert(nativeExports.has("Tooltip"), "Tooltip export missing from game UI");

    const topLeftHtml = renderToStaticMarkup(React.createElement(TopLeftButton));
    assert.match(topLeftHtml, /<button/);

    // 1. Non-company building: renders original panel cleanly without extra card
    currentSelectedJson = "null";
    const emptyHtml = renderToStaticMarkup(React.createElement(WrappedSelectedPanel, {}));
    assert.match(emptyHtml, /Game SelectedInfoPanel/);
    assert.doesNotMatch(emptyHtml, /Nationalize/);
    assert.doesNotMatch(emptyHtml, /Privatize/);

    const building = { index: 23, version: 2 };
    const makePayload = (extra) => JSON.stringify({
        building,
        company: { index: 49, version: 1 },
        isOwned: false,
        canConvert: false,
        hasCompany: false,
        companyCash: 0,
        balance: "9223372036854775807",
        reserve: "450000",
        arrears: "123",
        dividendRate: 60,
        daysInLoss: 3,
        workerCount: 12,
        maxWorkers: 20,
        customMaxWorkers: 20,
        protectedCount: 12,
        ...extra,
    });

    // Capture and exercise React element button onClick handlers safely with a render dispatcher
    const internals = React.__SECRET_INTERNALS_DO_NOT_USE_OR_YOU_WILL_BE_FIRED;
    const dispatcher = internals && internals.ReactCurrentDispatcher;
    function collectButtonsWithDispatcher(renderFn) {
        const prev = dispatcher ? dispatcher.current : null;
        if (dispatcher) {
            dispatcher.current = {
                useCallback: (fn) => fn,
                useMemo: (fn) => fn(),
                useState: (init) => [typeof init === "function" ? init() : init, () => {}],
                useEffect: () => {},
                useRef: (init) => ({ current: init }),
            };
        }
        try {
            const buttons = [];
            function walk(node) {
                if (!node || typeof node !== "object") return;
                if (Array.isArray(node)) {
                    node.forEach(walk);
                    return;
                }
                if (node.type === "button" && typeof node.props?.onClick === "function") {
                    buttons.push(node.props.onClick);
                } else if (typeof node.type === "function") {
                    walk(node.type(node.props || {}));
                    return;
                }
                if (node.props && node.props.children) {
                    walk(node.props.children);
                }
            }
            walk(renderFn());
            return buttons;
        } finally {
            if (dispatcher) dispatcher.current = prev;
        }
    }

    currentSelectedJson = makePayload({ isOwned: false, canConvert: true });
    const privateHtml = renderToStaticMarkup(React.createElement(WrappedSelectedPanel, {}));
    assert.match(privateHtml, /Game SelectedInfoPanel/);
    assert.match(privateHtml, /Private operating company/);
    assert.match(privateHtml, /Nationalize/);
    const privButtons = collectButtonsWithDispatcher(() => WrappedSelectedPanel.render({}, null));
    assert.equal(privButtons.length, 1);
    privButtons[0]();
    assert.deepEqual(triggers.pop(), ["soe", "convert", building]);

    currentSelectedJson = makePayload({ isOwned: true, canConvert: false });
    const ownedHtml = renderToStaticMarkup(React.createElement(WrappedSelectedPanel, {}));
    assert.match(ownedHtml, /Game SelectedInfoPanel/);
    assert.match(ownedHtml, /9,223,372,036,854,775,807/);
    assert.match(ownedHtml, /Privatize/);
    const ownedButtons = collectButtonsWithDispatcher(() => WrappedSelectedPanel.render({}, null));
    assert.equal(ownedButtons.length, 1);
    ownedButtons[0]();
    assert.deepEqual(triggers.pop(), ["soe", "revert", building]);

    currentSelectedJson = makePayload({ isOwned: true, canConvert: false, hasCompany: true, companyCash: 50000 });
    const ownedCashHtml = renderToStaticMarkup(React.createElement(WrappedSelectedPanel, {}));
    assert.match(ownedCashHtml, /50,000/);
    assert.match(ownedCashHtml, /All -&gt; SOE|All -> SOE/);
    assert.match(ownedCashHtml, /All -&gt; Company|All -> Company/);
    const cashButtons = collectButtonsWithDispatcher(() => WrappedSelectedPanel.render({}, null));
    assert.equal(cashButtons.length, 3);
    cashButtons[0]();
    assert.deepEqual(triggers.pop(), ["soe", "companyToSoe", building, "50000"]);
    cashButtons[1]();
    assert.deepEqual(triggers.pop(), ["soe", "soeToCompany", building, "9223372036854775807"]);
    cashButtons[2]();
    assert.deepEqual(triggers.pop(), ["soe", "revert", building]);

    console.log("SelectedInfoPanel dock renders cleanly in all states with zero InfoSectionBase.");
    console.log("Game UI exports (SelectedInfoPanel, FloatingButton, Tooltip) and CSS rules verified.");
}

main().catch((error) => {
    console.error(error);
    process.exitCode = 1;
});
