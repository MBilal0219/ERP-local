/** A picture as a data URL, made smaller (at most 1600 px, then JPEG) when it is too big to keep in the report. */
export async function imageDataUrl(file: File, maxChars = 880_000): Promise<string> {
  const read = (blob: Blob) => new Promise<string>((ok, fail) => {
    const r = new FileReader();
    r.onload = () => ok(String(r.result));
    r.onerror = () => fail(new Error('Could not read the picture'));
    r.readAsDataURL(blob);
  });
  const url = await read(file);
  if (url.length <= maxChars) return url;
  const img = await new Promise<HTMLImageElement>((ok, fail) => {
    const i = new Image();
    i.onload = () => ok(i);
    i.onerror = () => fail(new Error('Could not read the picture'));
    i.src = url;
  });
  for (const [side, quality] of [[1600, 0.85], [1200, 0.8], [900, 0.75], [600, 0.7]] as const) {
    const k = Math.min(1, side / Math.max(img.width, img.height));
    const canvas = document.createElement('canvas');
    canvas.width = Math.round(img.width * k);
    canvas.height = Math.round(img.height * k);
    const g = canvas.getContext('2d');
    if (g && file.type !== 'image/png') {
      g.fillStyle = '#FFFFFF';
      g.fillRect(0, 0, canvas.width, canvas.height);
    }
    g?.drawImage(img, 0, 0, canvas.width, canvas.height);
    const out = canvas.toDataURL(file.type === 'image/png' ? 'image/png' : 'image/jpeg', quality);
    if (out.length <= maxChars) return out;
    const jpeg = canvas.toDataURL('image/jpeg', quality);
    if (jpeg.length <= maxChars) return jpeg;
  }
  throw new Error('The picture is too big. Use one under about 600 KB.');
}
