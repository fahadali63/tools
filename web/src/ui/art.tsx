import { useId } from "react";
import type { Category } from "../lib/formats";

/** The Recast drop, exactly as drawn in the brand kit. */
export function Mark({ size = 24, className }: { size?: number; className?: string }) {
  const id = useId();
  return (
    <svg width={size} height={size} viewBox="0 0 100 100" fill="none" className={className} aria-hidden>
      <defs>
        <linearGradient id={`${id}g`} x1="67" y1="10.16" x2="15.46" y2="76.14" gradientUnits="userSpaceOnUse">
          <stop stopColor="var(--foil-1)" /><stop offset=".333" stopColor="var(--foil-2)" /><stop offset=".667" stopColor="var(--foil-3)" /><stop offset="1" stopColor="var(--foil-4)" />
        </linearGradient>
        <filter id={`${id}i`} x="16" y="-2" width="68" height="100" filterUnits="userSpaceOnUse" colorInterpolationFilters="sRGB">
          <feFlood floodOpacity="0" result="b" /><feBlend in="SourceGraphic" in2="b" result="s" />
          <feColorMatrix in="SourceAlpha" values="0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 127 0" result="h" /><feOffset dy="2" /><feGaussianBlur stdDeviation="1.5" />
          <feComposite in2="h" operator="arithmetic" k2="-1" k3="1" /><feColorMatrix values="0 0 0 0 1 0 0 0 0 1 0 0 0 0 1 0 0 0 .9 0" /><feBlend in2="s" result="e" />
          <feColorMatrix in="SourceAlpha" values="0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 127 0" result="h2" /><feOffset dy="-6" /><feGaussianBlur stdDeviation="6" />
          <feComposite in2="h2" operator="arithmetic" k2="-1" k3="1" /><feColorMatrix values="0 0 0 0 .4157 0 0 0 0 .2314 0 0 0 0 1 0 0 0 .35 0" /><feBlend in2="e" />
        </filter>
        <filter id={`${id}f`} x="25" y="31" width="22" height="26" filterUnits="userSpaceOnUse"><feGaussianBlur stdDeviation="1.5" /></filter>
      </defs>
      <path filter={`url(#${id}i)`} fill={`url(#${id}g)`} d="M50 4C50 4 16 40 16 62C16 71.0174 19.5821 79.6654 25.9584 86.0416C32.3346 92.4179 40.9826 96 50 96C59.0174 96 67.6654 92.4179 74.0416 86.0416C80.4179 79.6654 84 71.0174 84 62C84 40 50 4 50 4Z" />
      <path fill="#140B26" d="M50 82C50 82 38.5 69 38.5 58C38.5 54.95 39.7116 52.0249 41.8683 49.8683C44.0249 47.7116 46.95 46.5 50 46.5C53.05 46.5 55.9751 47.7116 58.1317 49.8683C60.2884 52.0249 61.5 54.95 61.5 58C61.5 69 50 82 50 82Z" />
      <path filter={`url(#${id}f)`} fill="#fff" fillOpacity=".7" d="M30.1709 53.3285C32.9811 55.0845 37.8689 52.3315 41.0883 47.1795C44.3076 42.0275 44.6393 36.4275 41.8291 34.6715C39.0189 32.9155 34.131 35.6685 30.9117 40.8205C27.6924 45.9725 27.3607 51.5725 30.1709 53.3285Z" />
    </svg>
  );
}

const WORD = "M3.744 78V51.504L3.648 27.6H15.744L15.456 48.528H16.224C16.608 43.088 17.376 38.768 18.528 35.568C19.68 32.304 21.12 29.968 22.848 28.56C24.64 27.152 26.656 26.448 28.896 26.448C29.984 26.448 31.104 26.608 32.256 26.928C33.472 27.184 34.688 27.632 35.904 28.272L35.136 43.536C33.856 42.832 32.576 42.32 31.296 42C30.016 41.616 28.832 41.424 27.744 41.424C25.568 41.424 23.712 42.096 22.176 43.44C20.64 44.784 19.456 46.768 18.624 49.392C17.856 51.952 17.472 55.088 17.472 58.8V78H3.744ZM57.1313 79.344C52.5872 79.344 48.7153 78.672 45.5153 77.328C42.3792 75.984 39.8193 74.128 37.8353 71.76C35.8512 69.392 34.4113 66.672 33.5153 63.6C32.6193 60.528 32.1712 57.232 32.1712 53.712C32.1712 50.064 32.6193 46.608 33.5153 43.344C34.4753 40.016 35.9152 37.072 37.8353 34.512C39.7552 31.952 42.2513 29.936 45.3232 28.464C48.3952 26.992 52.0112 26.256 56.1712 26.256C60.3312 26.256 63.9153 26.992 66.9232 28.464C69.9313 29.872 72.3313 31.856 74.1233 34.416C75.9792 36.976 77.1953 39.984 77.7712 43.44C78.4113 46.832 78.4433 50.576 77.8673 54.672L40.7153 55.248V47.472L67.3073 46.896L65.3873 51.408C65.7073 48.464 65.5793 45.936 65.0033 43.824C64.4273 41.712 63.4033 40.112 61.9313 39.024C60.5233 37.872 58.6033 37.296 56.1712 37.296C53.6113 37.296 51.5312 37.968 49.9313 39.312C48.3952 40.592 47.2752 42.416 46.5713 44.784C45.8672 47.152 45.5153 49.904 45.5153 53.04C45.5153 58.48 46.4753 62.48 48.3952 65.04C50.3792 67.6 53.3232 68.88 57.2272 68.88C59.0192 68.88 60.4912 68.656 61.6432 68.208C62.8593 67.696 63.8193 67.024 64.5233 66.192C65.2913 65.296 65.8033 64.272 66.0592 63.12C66.3792 61.968 66.5072 60.72 66.4433 59.376L79.1152 60.144C79.2433 62.384 78.9553 64.656 78.2513 66.96C77.6113 69.2 76.4273 71.248 74.6992 73.104C73.0353 74.96 70.7313 76.464 67.7873 77.616C64.9072 78.768 61.3553 79.344 57.1313 79.344ZM102.655 79.344C98.3027 79.344 94.5267 78.672 91.3267 77.328C88.1908 75.984 85.5987 74.128 83.5507 71.76C81.5027 69.328 79.9987 66.544 79.0387 63.408C78.0787 60.272 77.5987 56.912 77.5987 53.328C77.5987 49.68 78.0787 46.256 79.0387 43.056C79.9987 39.792 81.4707 36.912 83.4547 34.416C85.4387 31.856 87.9987 29.872 91.1348 28.464C94.3347 26.992 98.1107 26.256 102.463 26.256C107.583 26.256 111.743 27.248 114.943 29.232C118.207 31.152 120.511 33.68 121.855 36.816C123.199 39.888 123.647 43.216 123.199 46.8L111.103 47.856C111.167 45.488 110.847 43.536 110.143 42C109.439 40.4 108.415 39.216 107.071 38.448C105.727 37.616 104.095 37.2 102.175 37.2C100.639 37.2 99.1987 37.488 97.8547 38.064C96.5747 38.64 95.4547 39.568 94.4947 40.848C93.5347 42.064 92.7987 43.664 92.2867 45.648C91.7747 47.568 91.5187 49.904 91.5187 52.656C91.5187 56.176 91.9667 59.152 92.8627 61.584C93.7587 63.952 95.0387 65.776 96.7027 67.056C98.4307 68.272 100.479 68.88 102.847 68.88C105.407 68.88 107.359 68.304 108.703 67.152C110.111 65.936 111.071 64.432 111.583 62.64C112.095 60.784 112.223 58.896 111.967 56.976L124.735 57.648C125.055 60.528 124.863 63.28 124.159 65.904C123.455 68.464 122.207 70.768 120.415 72.816C118.623 74.864 116.255 76.464 113.311 77.616C110.367 78.768 106.815 79.344 102.655 79.344ZM137.803 79.344C135.18 79.344 132.715 78.896 130.411 78C128.172 77.04 126.315 75.568 124.843 73.584C123.436 71.6 122.731 68.944 122.731 65.616C122.731 62.544 123.308 60.048 124.46 58.128C125.675 56.144 127.308 54.576 129.355 53.424C131.404 52.272 133.644 51.376 136.076 50.736C138.508 50.096 140.971 49.552 143.467 49.104C146.859 48.464 149.387 47.984 151.051 47.664C152.78 47.28 153.932 46.832 154.508 46.32C155.083 45.744 155.372 44.976 155.372 44.016C155.372 41.84 154.604 40.208 153.068 39.12C151.532 37.968 149.516 37.392 147.02 37.392C145.548 37.392 144.044 37.68 142.508 38.256C140.971 38.768 139.691 39.728 138.667 41.136C137.708 42.544 137.228 44.496 137.228 46.992L124.843 45.936C124.843 42.096 125.484 38.928 126.764 36.432C128.107 33.872 129.9 31.856 132.139 30.384C134.38 28.912 136.844 27.856 139.531 27.216C142.219 26.576 144.876 26.256 147.499 26.256C152.236 26.256 156.172 27.152 159.307 28.944C162.508 30.672 164.908 33.232 166.508 36.624C168.107 40.016 168.908 44.176 168.908 49.104V58.224C168.908 60.4 168.908 62.608 168.908 64.848C168.908 67.024 168.908 69.232 168.908 71.472C168.971 73.648 169.004 75.824 169.004 78H156.812C156.876 75.568 156.939 73.104 157.004 70.608C157.068 68.112 157.1 65.52 157.1 62.832H156.523C156.204 65.84 155.212 68.592 153.548 71.088C151.883 73.584 149.708 75.6 147.02 77.136C144.331 78.608 141.26 79.344 137.803 79.344ZM143.18 69.072C144.46 69.072 145.803 68.816 147.212 68.304C148.684 67.728 150.027 66.896 151.243 65.808C152.46 64.656 153.452 63.184 154.219 61.392C154.988 59.536 155.372 57.296 155.372 54.672L155.467 52.464L157.964 51.984C157.452 52.88 156.523 53.584 155.18 54.096C153.9 54.608 152.46 55.024 150.859 55.344C149.26 55.6 147.628 55.888 145.964 56.208C144.299 56.528 142.764 56.944 141.355 57.456C139.948 57.968 138.796 58.704 137.9 59.664C137.068 60.56 136.652 61.808 136.652 63.408C136.652 65.2 137.26 66.608 138.476 67.632C139.691 68.592 141.26 69.072 143.18 69.072ZM191.583 79.344C188.255 79.344 185.151 78.992 182.271 78.288C179.455 77.648 176.991 76.592 174.879 75.12C172.831 73.648 171.263 71.696 170.175 69.264C169.087 66.768 168.639 63.792 168.831 60.336L180.927 59.184C180.991 61.552 181.471 63.504 182.367 65.04C183.263 66.512 184.511 67.6 186.111 68.304C187.775 68.944 189.759 69.264 192.063 69.264C194.495 69.264 196.511 68.88 198.111 68.112C199.711 67.28 200.511 65.968 200.511 64.176C200.511 63.088 200.159 62.224 199.455 61.584C198.815 60.944 197.727 60.368 196.191 59.856C194.655 59.344 192.575 58.768 189.951 58.128C186.879 57.424 184.063 56.688 181.503 55.92C178.943 55.088 176.735 54.128 174.879 53.04C173.023 51.888 171.583 50.48 170.559 48.816C169.599 47.088 169.119 44.976 169.119 42.48C169.119 39.088 170.015 36.208 171.807 33.84C173.663 31.408 176.191 29.552 179.391 28.272C182.655 26.928 186.399 26.256 190.623 26.256C194.463 26.256 198.015 26.864 201.279 28.08C204.607 29.296 207.231 31.28 209.151 34.032C211.071 36.72 211.807 40.304 211.359 44.784L199.455 45.936C199.647 43.888 199.359 42.16 198.591 40.752C197.823 39.344 196.671 38.288 195.135 37.584C193.663 36.816 191.903 36.432 189.855 36.432C187.423 36.432 185.503 36.912 184.095 37.872C182.751 38.768 182.079 39.952 182.079 41.424C182.079 42.64 182.495 43.632 183.327 44.4C184.223 45.168 185.503 45.808 187.167 46.32C188.831 46.768 190.943 47.28 193.503 47.856C195.679 48.304 197.919 48.88 200.223 49.584C202.591 50.224 204.767 51.12 206.751 52.272C208.799 53.36 210.431 54.864 211.647 56.784C212.927 58.64 213.567 61.04 213.567 63.984C213.567 67.056 212.703 69.776 210.975 72.144C209.311 74.448 206.847 76.24 203.583 77.52C200.319 78.736 196.319 79.344 191.583 79.344ZM232.365 79.056C226.797 79.056 222.605 77.616 219.789 74.736C217.037 71.856 215.661 67.408 215.661 61.392V38.544H209.997V29.52H210.765C214.285 29.136 216.781 28.016 218.253 26.16C219.789 24.24 220.717 21.36 221.037 17.52L221.133 16.272H229.389V27.6H241.389V38.832H229.389V60.144C229.389 62.576 229.965 64.336 231.117 65.424C232.333 66.512 233.837 67.056 235.629 67.056C236.589 67.056 237.549 66.928 238.509 66.672C239.533 66.352 240.493 65.936 241.389 65.424V77.712C239.533 78.224 237.869 78.576 236.397 78.768C234.925 78.96 233.581 79.056 232.365 79.056Z";
export const Wordmark = ({ height = 21, className }: { height?: number; className?: string }) => (
  <svg height={height} width={(height * 244) / 92} viewBox="0 0 244 92" className={className} role="img" aria-label="recast"><path fill="currentColor" d={WORD} /></svg>
);

export const Lockup = ({ size = 22 }: { size?: number }) => (
  <span className="inline-flex items-center" style={{ gap: size * 0.19 }}><Mark size={size} /><Wordmark height={size * 0.96} /></span>
);

/** The foil app icon. */
export const AppIcon = ({ size = 52 }: { size?: number }) => (
  <span className="inline-grid place-items-center" style={{ width: size, height: size, borderRadius: size * 0.233, background: "var(--foil)", boxShadow: "inset 0 2px 2px rgb(255 255 255 / .8)" }}><Mark size={size * 0.622} /></span>
);

export const CATEGORY_VAR: Record<Category, string> = {
  image: "var(--f-image)", pdf: "var(--f-pdf)", video: "var(--f-video)", audio: "var(--f-audio)", doc: "var(--f-doc)",
  data: "var(--f-data)", archive: "var(--f-archive)", other: "var(--f-other)",
};

// Line icons from the brand kit's 24 px grid.
const GLYPH: Record<string, React.ReactNode> = {
  image: <><rect x="3" y="3" width="18" height="18" rx="2" /><circle cx="9" cy="9" r="2" /><path d="m21 15-3.1-3.1a2 2 0 0 0-2.8 0L6 21" /></>,
  file: <><path d="M15 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7Z" /><path d="M14 2v4a2 2 0 0 0 2 2h4M10 9H8M16 13H8M16 17H8" /></>,
  film: <><rect x="3" y="3" width="18" height="18" rx="2" /><path d="M7 3v18M3 7.5h4M3 12h18M3 16.500h4M17 3v18M17 7.500h4M17 16.500h4" /></>,
  music: <><path d="M9 18V5l12-2v13" /><circle cx="6" cy="18" r="3" /><circle cx="18" cy="16" r="3" /></>,
  table: <><rect x="3" y="3" width="18" height="18" rx="2" /><path d="M12 3v18M3 9h18M3 15h18" /></>,
  archive: <><rect x="2" y="3" width="20" height="5" rx="1" /><path d="M4 8v11a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8M10 12h4" /></>,
  drop: <path d="M12 3S5 10 5 15a7 7 0 0 0 14 0C19 10 12 3 12 3Z" />,
};
const CAT_GLYPH: Record<Category, string> = { image: "image", pdf: "file", video: "film", audio: "music", doc: "file", data: "table", archive: "archive", other: "file" };

export function Glyph({ category, size, stroke = 2 }: { category: Category | "drop"; size: number; stroke?: number }) {
  return (
    <svg width={size} height={size} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={stroke} strokeLinecap="round" strokeLinejoin="round" aria-hidden>
      {GLYPH[category === "drop" ? "drop" : CAT_GLYPH[category]]}
    </svg>
  );
}

/** A file's coloured badge: 32, 44 or 64 px in the design. */
export function FileBadge({ category, size = 44 }: { category: Category; size?: number }) {
  return (
    <span className="badge" style={{ width: size, height: size, borderRadius: size * 0.3, backgroundColor: CATEGORY_VAR[category] }}>
      <Glyph category={category} size={Math.round(size * 0.4545)} />
    </span>
  );
}

const LABEL: Record<Category | "drop", string> = { image: "PNG", pdf: "PDF", video: "MP4", audio: "MP3", doc: "DOC", data: "CSV", archive: "ZIP", other: "ANY", drop: "ANY" };

/** The glass folder illustration (200 × 168 in the brand kit). */
export function Folder({ category = "drop", width = 124, label }: { category?: Category | "drop"; width?: number; label?: string }) {
  const id = useId();
  const color = category === "drop" ? "var(--brand)" : CATEGORY_VAR[category];
  const paper = (w: number, rows: number[]) => (
    <>
      <rect width={w} height="104" rx="12" fill="#fff" filter={`url(#${id}p)`} />
      {rows.map((r, i) => <rect key={i} x="12" y={16 + i * 14} width={r} height="6" rx="3" fill="#140b26" fillOpacity={i ? 0.1 : 0.22} />)}
    </>
  );
  return (
    <svg className="folder" width={width} height={width * 0.84} viewBox="0 0 200 168" fill="none" style={{ overflow: "visible" }} aria-hidden>
      <defs>
        <linearGradient id={`${id}b`} x1="0" y1="0" x2="0" y2="1"><stop stopColor="#000" stopOpacity="0" /><stop offset="1" stopColor="#000" stopOpacity=".35" /></linearGradient>
        <linearGradient id={`${id}w`} x1="0" y1="0" x2="0" y2="1"><stop stopColor="#fff" stopOpacity=".55" /><stop offset="1" stopColor="#fff" stopOpacity=".08" /></linearGradient>
        <filter id={`${id}p`} x="-20%" y="-20%" width="140%" height="150%"><feDropShadow dx="0" dy="4" stdDeviation="5" floodColor="#2a1650" floodOpacity=".12" /></filter>
        <filter id={`${id}s`} x="-20%" y="-20%" width="140%" height="180%"><feDropShadow dx="0" dy="14" stdDeviation="13" floodColor="#2a1650" floodOpacity=".18" /></filter>
      </defs>
      <rect x="18" y="20" width="164" height="118" rx="22" fill={color} /><rect x="18" y="20" width="164" height="118" rx="22" fill={`url(#${id}b)`} />
      <path d="M36 10h44a10 10 0 0 1 10 10v14H26V20a10 10 0 0 1 10-10Z" fill={color} />
      <g transform="translate(54.500 8) rotate(8)">{paper(88, [52.800, 49.400, 63.400, 49.400])}</g>
      <g transform="translate(76 10.800) rotate(-6)">{paper(84, [50.400, 46.500, 60.500, 46.500])}</g>
      <g filter={`url(#${id}s)`}><rect x="8" y="60" width="184" height="104" rx="24" fill={color} /></g>
      <rect x="8.600" y="60.600" width="182.800" height="102.800" rx="23.400" fill={`url(#${id}w)`} stroke="#fff" strokeOpacity=".7" strokeWidth="1.200" />
      <g transform="translate(26 118) scale(1.250)" stroke="#fff" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">{GLYPH[category === "drop" ? "drop" : CAT_GLYPH[category]]}</g>
      <rect x="137" y="122" width="41" height="24" rx="12" fill="#fff" fillOpacity=".6" />
      <text x="157.500" y="138" textAnchor="middle" fill="#140b26" style={{ font: "500 11px var(--font-mono)" }}>{label ?? LABEL[category]}</text>
    </svg>
  );
}
