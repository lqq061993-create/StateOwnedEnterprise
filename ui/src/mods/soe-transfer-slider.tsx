import React, { useCallback, useEffect, useRef, useState } from "react";
import {
    computePermille,
    formatMoney,
    normalizeNonNegativeDecimal,
    parseTransferAmount,
    scaleDecimalByPermille,
} from "./soe-bindings";

export interface SoeTransferSliderProps {
    available: string | number;
    valueText: string;
    onChangeText: (next: string) => void;
    placeholder?: string;
    accentGradient?: string;
    disabled?: boolean;
    maxLabel?: string;
}

const DEFAULT_GRADIENT = "linear-gradient(90deg, #00e5ff 0%, #6366f1 42%, #ec4899 78%, #f59e0b 100%)";
const PRESETS = [
    { label: "25%", permille: 250 },
    { label: "50%", permille: 500 },
    { label: "75%", permille: 750 },
    { label: "100%", permille: 1000 },
];

export const SoeTransferSlider: React.FC<SoeTransferSliderProps> = ({
    available,
    valueText,
    onChangeText,
    placeholder,
    accentGradient = DEFAULT_GRADIENT,
    disabled = false,
    maxLabel,
}) => {
    const trackRef = useRef<HTMLDivElement | null>(null);
    const [dragging, setDragging] = useState(false);

    const cleanAvailable = normalizeNonNegativeDecimal(available);
    const hasFunds = cleanAvailable !== "0";
    const parsed = parseTransferAmount(valueText) ?? "0";
    const permille = hasFunds ? computePermille(parsed, cleanAvailable) : 0;
    const pct = (permille / 10).toFixed(permille % 10 === 0 ? 0 : 1);

    const applyClientX = useCallback(
        (clientX: number) => {
            if (disabled || !hasFunds || !trackRef.current) return;
            const rect = trackRef.current.getBoundingClientRect();
            if (rect.width <= 0) return;
            const ratio = Math.min(1, Math.max(0, (clientX - rect.left) / rect.width));
            const nextPermille = Math.round(ratio * 1000);
            const scaled = scaleDecimalByPermille(cleanAvailable, nextPermille);
            onChangeText(scaled);
        },
        [cleanAvailable, disabled, hasFunds, onChangeText]
    );

    useEffect(() => {
        if (!dragging) return;
        const onMove = (e: MouseEvent) => applyClientX(e.clientX);
        const onUp = () => setDragging(false);
        window.addEventListener("mousemove", onMove);
        window.addEventListener("mouseup", onUp);
        return () => {
            window.removeEventListener("mousemove", onMove);
            window.removeEventListener("mouseup", onUp);
        };
    }, [applyClientX, dragging]);

    const onTrackMouseDown = useCallback(
        (e: React.MouseEvent<HTMLDivElement>) => {
            if (disabled || !hasFunds) return;
            e.preventDefault();
            setDragging(true);
            applyClientX(e.clientX);
        },
        [applyClientX, disabled, hasFunds]
    );

    return (
        <div style={sliderStyles.wrap}>
            <div style={sliderStyles.topBar}>
                <span style={sliderStyles.availText}>
                    {maxLabel ? `${maxLabel}: ` : ""}
                    {formatMoney(cleanAvailable)}
                </span>
                <span style={sliderStyles.pctBadge}>{pct}%</span>
            </div>

            <div
                ref={trackRef}
                style={{
                    ...sliderStyles.trackHit,
                    opacity: disabled || !hasFunds ? 0.45 : 1,
                    cursor: disabled || !hasFunds ? "default" : "pointer",
                }}
                onMouseDown={onTrackMouseDown}
            >
                <div style={sliderStyles.trackBg}>
                    <div
                        style={{
                            ...sliderStyles.trackFill,
                            width: `${permille / 10}%`,
                            backgroundImage: accentGradient,
                        }}
                    />
                </div>
                <div
                    style={{
                        ...sliderStyles.thumb,
                        left: `${permille / 10}%`,
                        backgroundImage: accentGradient,
                        transform: dragging ? "translate(-50%, -50%) scale(1.18)" : "translate(-50%, -50%)",
                    }}
                />
            </div>

            <div style={sliderStyles.controlsRow}>
                <input
                    style={sliderStyles.input}
                    value={valueText}
                    disabled={disabled}
                    onChange={(e) => onChangeText(e.target.value)}
                    placeholder={placeholder}
                />
                {PRESETS.map((preset) => (
                    <button
                        key={preset.permille}
                        style={sliderStyles.presetBtn}
                        disabled={disabled || !hasFunds}
                        onClick={() => onChangeText(scaleDecimalByPermille(cleanAvailable, preset.permille))}
                    >
                        {preset.label}
                    </button>
                ))}
            </div>
        </div>
    );
};

const sliderStyles: Record<string, React.CSSProperties> = {
    wrap: {
        display: "flex",
        flexDirection: "column",
        gap: 6,
        marginTop: 6,
    },
    topBar: {
        display: "flex",
        justifyContent: "space-between",
        alignItems: "center",
        fontSize: 12,
    },
    availText: {
        color: "#9db7d4",
    },
    pctBadge: {
        padding: "1px 8px",
        borderRadius: 999,
        background: "rgba(99, 102, 241, 0.25)",
        border: "1px solid rgba(129, 140, 248, 0.55)",
        color: "#e0e7ff",
        fontWeight: 600,
        fontSize: 11,
    },
    trackHit: {
        position: "relative",
        height: 22,
        display: "flex",
        alignItems: "center",
        userSelect: "none",
        pointerEvents: "auto",
    },
    trackBg: {
        width: "100%",
        height: 8,
        borderRadius: 999,
        background: "rgba(15, 23, 42, 0.85)",
        border: "1px solid rgba(148, 163, 184, 0.25)",
        overflow: "hidden",
    },
    trackFill: {
        height: "100%",
        borderRadius: 999,
    },
    thumb: {
        position: "absolute",
        top: "50%",
        width: 16,
        height: 16,
        borderRadius: "50%",
        border: "2px solid #ffffff",
        boxShadow: "0 0 10px rgba(99, 102, 241, 0.85)",
        pointerEvents: "none",
    },
    controlsRow: {
        display: "flex",
        flexDirection: "row",
        alignItems: "center",
        gap: 6,
    },
    input: {
        flex: 1,
        minWidth: 110,
        padding: "6px 10px",
        background: "rgba(8, 13, 23, 0.72)",
        border: "1px solid rgba(99, 102, 241, 0.42)",
        borderRadius: 6,
        color: "#f1f5f9",
        fontSize: 13,
    },
    presetBtn: {
        padding: "5px 8px",
        background: "rgba(56, 189, 248, 0.16)",
        border: "1px solid rgba(56, 189, 248, 0.35)",
        borderRadius: 6,
        color: "#bae6fd",
        cursor: "pointer",
        fontSize: 11,
        fontWeight: 600,
    },
};
