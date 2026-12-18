/**
 * Draws barcodes and QR codes (module 06b) with bwip-js, in the browser, and checks that a drawn code still scans
 * (BarcodeDetector where the browser has it, otherwise zxing-wasm, served from /vendor — never a CDN).
 * Both libraries load on first use, so pages without codes do not pay for them.
 */

/** The API's barcode type names → bwip-js encoder ids. */
const BCID: Record<string, string> = {
  Code128: 'code128',
  Ean13: 'ean13',
  Ean8: 'ean8',
  UpcA: 'upca',
  Itf14: 'itf14',
  Gs1_128: 'gs1-128',
  QrCode: 'qrcode',
  DataMatrix: 'datamatrix',
  Code39: 'code39',
};

/** Two-dimensional codes are square and carry no human-readable line. */
export function isSquare(symbology: string): boolean {
  return symbology === 'QrCode' || symbology === 'DataMatrix';
}

/** The largest share of a QR code's area a logo (with its white pad) may cover: error correction H restores up to 30%. */
export const MAX_LOGO_PERCENT = 20;

/** Width of the logo pad as a fraction of the code's side, for a logo covering `percent` of the area. */
export function logoSide(percent: number): number {
  const p = Math.min(Math.max(percent, 0), MAX_LOGO_PERCENT);
  return Math.sqrt(p / 100);
}

export interface DrawnCode {
  /** The SVG markup, sized by its viewBox only so the container decides the size. */
  svg: string;
  width: number;
  height: number;
}

type Bwip = typeof import('bwip-js/browser');
let bwip: Promise<Bwip> | null = null;

export interface DrawOptions {
  /** The human-readable line under a barcode (default on). A label draws its own, so it turns this off. */
  text?: boolean;
  /** Fill the box: bars stretch to its width and height (every bar by the same factor, so it still scans). */
  stretch?: boolean;
}

/** Draws a code as SVG. Throws with the encoder's message when the value does not fit the type. */
export async function drawCode(value: string, symbology: string, withLogo = false, draw: DrawOptions = {}): Promise<DrawnCode> {
  bwip ??= import('bwip-js/browser');
  const lib = await bwip;
  const bcid = BCID[symbology] ?? 'code128';
  const square = isSquare(symbology);
  const options = {
    bcid,
    text: value,
    scale: 3,
    paddingwidth: square ? 2 : 6,
    paddingheight: 2,
    // textyoffset is in points, up is positive: below 0 keeps the digits under the bars with a small gap.
    ...(square ? {} : { height: 12, ...(draw.text === false ? {} : { includetext: true, textxalign: 'center', textsize: 10, textyoffset: -2 }) }),
    ...(symbology === 'QrCode' ? { eclevel: withLogo ? 'H' : 'M' } : {}),
  };
  const raw = lib.toSVG(options as Parameters<Bwip['toSVG']>[0]);
  const box = /viewBox="0 0 ([\d.]+) ([\d.]+)"/.exec(raw);
  const width = box ? Number(box[1]) : 100;
  const height = box ? Number(box[2]) : 100;
  const svg = raw.replace(/<svg([^>]*?)\swidth="[\d.]+"\s+height="[\d.]+"/, '<svg$1').replace('<svg', `<svg preserveAspectRatio="${draw.stretch && !square ? 'none' : 'xMidYMid meet'}" style="width:100%;height:100%;display:block"`);
  return { svg, width, height };
}

/** The encoder's message without bwip's "bwipp.xxx: " prefix. */
export function drawError(error: unknown): string {
  const text = error instanceof Error ? error.message : String(error);
  return text.replace(/^bwipp?\.\w+#?\d*:\s*/i, '') || 'This code cannot be drawn.';
}

export type ScanResult = 'ok' | 'wrong' | 'unreadable' | 'unavailable';

function loadImage(src: string): Promise<HTMLImageElement> {
  return new Promise((resolve, reject) => {
    const img = new Image();
    img.onload = () => resolve(img);
    img.onerror = () => reject(new Error('image'));
    img.src = src;
  });
}

/**
 * Draws the code (and the logo on its white pad, as the screen shows it) on a canvas and reads it back.
 * ok = it scans as `value`; wrong = it scans as something else; unreadable = no code found; unavailable = no reader here.
 */
export async function scanCheck(value: string, symbology: string, logo: string | null, logoPercent: number): Promise<ScanResult> {
  const drawn = await drawCode(value, symbology, !!logo);
  const scale = 4;
  const canvas = document.createElement('canvas');
  canvas.width = Math.round(drawn.width * scale);
  canvas.height = Math.round(drawn.height * scale);
  const ctx = canvas.getContext('2d');
  if (!ctx) return 'unavailable';
  ctx.fillStyle = '#fff';
  ctx.fillRect(0, 0, canvas.width, canvas.height);
  const sized = drawn.svg.replace('<svg', `<svg width="${canvas.width}" height="${canvas.height}"`);
  // a data URL: the app's CSP allows data: images, not blob:
  const url = `data:image/svg+xml;base64,${btoa(sized)}`;
  ctx.drawImage(await loadImage(url), 0, 0, canvas.width, canvas.height);
  if (logo && symbology === 'QrCode') {
    const side = Math.min(canvas.width, canvas.height) * logoSide(logoPercent);
    const x = (canvas.width - side) / 2;
    const y = (canvas.height - side) / 2;
    ctx.fillStyle = '#fff';
    ctx.fillRect(x, y, side, side);
    const pad = side * 0.1;
    const img = await loadImage(logo);
    const fit = Math.min((side - 2 * pad) / img.width, (side - 2 * pad) / img.height);
    const w = img.width * fit;
    const h = img.height * fit;
    ctx.drawImage(img, x + (side - w) / 2, y + (side - h) / 2, w, h);
  }
  const texts = await readCodes(canvas, ctx);
  if (texts === null) return 'unavailable';
  if (texts.length === 0) return 'unreadable';
  return texts.some((t) => t === value || t.endsWith(value)) ? 'ok' : 'wrong';
}

interface DetectedCode {
  rawValue: string;
}
interface Detector {
  detect(source: CanvasImageSource): Promise<DetectedCode[]>;
}

let zxingReady = false;

async function readCodes(canvas: HTMLCanvasElement, ctx: CanvasRenderingContext2D): Promise<string[] | null> {
  const Native = (globalThis as unknown as { BarcodeDetector?: new () => Detector }).BarcodeDetector;
  if (Native) {
    try {
      return (await new Native().detect(canvas)).map((c) => c.rawValue);
    } catch {
      // fall through to zxing
    }
  }
  try {
    const zxing = await import('zxing-wasm/reader');
    if (!zxingReady) {
      zxing.prepareZXingModule({ overrides: { locateFile: (path: string, prefix: string) => (path.endsWith('.wasm') ? '/vendor/zxing_reader.wasm' : prefix + path) } });
      zxingReady = true;
    }
    const results = await zxing.readBarcodes(ctx.getImageData(0, 0, canvas.width, canvas.height), { tryHarder: true, maxNumberOfSymbols: 1 });
    return results.filter((r) => r.isValid).map((r) => r.text);
  } catch {
    return null;
  }
}
