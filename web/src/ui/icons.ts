import {
  AudioLines, Archive, Binary, BoxSelect, Contrast, EyeOff, Film, FlipHorizontal, Gauge, Hash, Image, Images, Info, ListOrdered, Merge, Minimize2, Music, Rabbit,
  RotateCw, ScanText, Scissors, Sparkles, Stamp, Volume2, VolumeX, Wrench, LayoutGrid, type LucideIcon,
} from "lucide-react";

const ICONS: Record<string, LucideIcon> = {
  Compress: Gauge, Resize: Minimize2, Rotate: RotateCw, "Strip EXIF": EyeOff, OCR: ScanText, Text: ScanText, Mono: Contrast, Flip: FlipHorizontal, Stamp, Favicon: LayoutGrid,
  Merge, Split: Scissors, Numbers: ListOrdered, Images, Info, Trim: Scissors, GIF: Image, Mute: VolumeX, Audio: Music, Frames: Film, Normalize: AudioLines, Louder: Volume2,
  Fade: AudioLines, Speed: Rabbit, Silence: VolumeX, Waveform: AudioLines, Hash, Base64: Binary, ZIP: Archive, Crop: BoxSelect, Enhance: Sparkles,
};
export const actionIcon = (name?: string): LucideIcon => ICONS[name ?? ""] ?? Wrench;
