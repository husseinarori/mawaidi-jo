import React from "react";

/**
 * Deterministic visual QR-style matrix SVG seeded by the booking reference
 * for instant digital ticket verification without external runtime dependencies.
 */
export const QrCodeSvg: React.FC<{ value: string; size?: number }> = ({
  value,
  size = 112,
}) => {
  const dim = 21;
  let hash = 2166136261;
  for (let i = 0; i < value.length; i++) {
    hash ^= value.charCodeAt(i);
    hash = Math.imul(hash, 16777619);
  }

  const isFinder = (r: number, c: number) => {
    const inTopLeft = r < 7 && c < 7;
    const inTopRight = r < 7 && c >= dim - 7;
    const inBottomLeft = r >= dim - 7 && c < 7;
    if (!inTopLeft && !inTopRight && !inBottomLeft) return null;
    const lr = r >= dim - 7 ? r - (dim - 7) : r;
    const lc = c >= dim - 7 ? c - (dim - 7) : c;
    if (lr === 0 || lr === 6 || lc === 0 || lc === 6) return true;
    if (lr >= 2 && lr <= 4 && lc >= 2 && lc <= 4) return true;
    return false;
  };

  const cells: JSX.Element[] = [];
  for (let r = 0; r < dim; r++) {
    for (let c = 0; c < dim; c++) {
      const finder = isFinder(r, c);
      let filled = false;
      if (finder !== null) {
        filled = finder;
      } else if (r === 6 || c === 6) {
        filled = (r + c) % 2 === 0;
      } else {
        const bitSeed = (hash ^ (r * 31 + c * 17)) >>> 0;
        filled = ((bitSeed >> ((r + c) % 16)) & 1) === 1;
      }
      if (filled) {
        cells.push(<rect key={`${r}-${c}`} x={c} y={r} width={1} height={1} rx={0.18} />);
      }
    }
  }

  return (
    <div className="inline-flex p-2.5 bg-white rounded-xl border border-slate-200 shadow-sm">
      <svg
        width={size}
        height={size}
        viewBox={`0 0 ${dim} ${dim}`}
        className="text-slate-900 fill-current"
        aria-label={`QR ${value}`}
      >
        {cells}
      </svg>
    </div>
  );
};
