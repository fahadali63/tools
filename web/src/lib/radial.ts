export type Pt = [number, number];

/** Angle in degrees, clockwise from 12 o'clock. */
export const polar = (cx: number, cy: number, r: number, deg: number): Pt => {
  const a = (deg * Math.PI) / 180;
  return [cx + r * Math.sin(a), cy - r * Math.cos(a)];
};

const f = (p: Pt) => `${p[0].toFixed(2)} ${p[1].toFixed(2)}`;
const toDeg = (r: number) => (r * 180) / Math.PI;

/** Annular sector with optional rounded corners (corner circles tangent to arcs and radial edges). */
export function sectorPath(
  cx: number,
  cy: number,
  r0: number,
  r1: number,
  a0: number,
  a1: number,
  corner = 0,
) {
  const span = a1 - a0;
  const c = Math.max(0, Math.min(corner, (r1 - r0) / 2 - 0.5));
  if (c < 0.5) {
    const large = span > 180 ? 1 : 0;
    return `M${f(polar(cx, cy, r0, a0))} L${f(polar(cx, cy, r1, a0))} A${r1} ${r1} 0 ${large} 1 ${f(polar(cx, cy, r1, a1))} L${f(polar(cx, cy, r0, a1))} A${r0} ${r0} 0 ${large} 0 ${f(polar(cx, cy, r0, a0))} Z`;
  }
  const to = toDeg(Math.asin(c / (r1 - c)));
  const ti = Math.min(toDeg(Math.asin(c / (r0 + c))), span / 2 - 0.1);
  const dOut = Math.sqrt((r1 - c) ** 2 - c ** 2);
  const dIn = Math.sqrt((r0 + c) ** 2 - c ** 2);
  const largeO = span - 2 * to > 180 ? 1 : 0;
  const largeI = span - 2 * ti > 180 ? 1 : 0;
  return [
    `M${f(polar(cx, cy, dIn, a0))}`,
    `L${f(polar(cx, cy, dOut, a0))}`,
    `A${c} ${c} 0 0 1 ${f(polar(cx, cy, r1, a0 + to))}`,
    `A${r1} ${r1} 0 ${largeO} 1 ${f(polar(cx, cy, r1, a1 - to))}`,
    `A${c} ${c} 0 0 1 ${f(polar(cx, cy, dOut, a1))}`,
    `L${f(polar(cx, cy, dIn, a1))}`,
    `A${c} ${c} 0 0 1 ${f(polar(cx, cy, r0, a1 - ti))}`,
    `A${r0} ${r0} 0 ${largeI} 0 ${f(polar(cx, cy, r0, a0 + ti))}`,
    `A${c} ${c} 0 0 1 ${f(polar(cx, cy, dIn, a0))}`,
    "Z",
  ].join(" ");
}
