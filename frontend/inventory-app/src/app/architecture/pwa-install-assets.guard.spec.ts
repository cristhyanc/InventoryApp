import * as fs from 'fs';
import * as path from 'path';
import * as zlib from 'zlib';

/**
 * Issue #1386's acceptance criteria for making Restockroo installable: a web app manifest with the
 * required fields and icon set, every icon path actually present at its stated pixel size, the
 * manifest and every icon covered by `angular.json`'s build assets, the required `index.html`
 * install metadata, and the static web app config's `.webmanifest` MIME type and fallback
 * exclusion. This file reads the real committed files rather than restating their content, so a
 * future edit that silently breaks one of them fails here.
 */
const projectRoot = path.resolve(__dirname, '../../..');

function readPngDimensions(filePath: string): { width: number; height: number } {
  const buf = fs.readFileSync(filePath);
  const signature = buf.subarray(0, 8);
  const pngSignature = Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]);
  if (!signature.equals(pngSignature)) {
    throw new Error(`${filePath} is not a PNG file`);
  }
  return { width: buf.readUInt32BE(16), height: buf.readUInt32BE(20) };
}

/**
 * Reads the pixels of a truecolour-with-alpha 8-bit PNG (what the icon export writes), so the
 * tests below can check the artwork's own properties rather than only its header.
 */
function readPngPixels(filePath: string): { width: number; height: number; pixelAt(x: number, y: number): number[] } {
  const buf = fs.readFileSync(filePath);
  const { width, height } = readPngDimensions(filePath);
  if (buf[24] !== 8 || buf[25] !== 6 || buf[28] !== 0) {
    throw new Error(`${filePath} is not an 8-bit RGBA non-interlaced PNG`);
  }
  const parts: Buffer[] = [];
  for (let pos = 8; pos < buf.length; ) {
    const length = buf.readUInt32BE(pos);
    const type = buf.toString('ascii', pos + 4, pos + 8);
    if (type === 'IDAT') {
      parts.push(buf.subarray(pos + 8, pos + 8 + length));
    }
    pos += 12 + length;
    if (type === 'IEND') {
      break;
    }
  }
  const raw = zlib.inflateSync(Buffer.concat(parts));
  const stride = width * 4;
  const pixels = Buffer.alloc(stride * height);
  let read = 0;
  for (let y = 0; y < height; y++) {
    const filter = raw[read++];
    for (let i = 0; i < stride; i++) {
      const value = raw[read + i];
      const left = i >= 4 ? pixels[y * stride + i - 4] : 0;
      const up = y > 0 ? pixels[(y - 1) * stride + i] : 0;
      const upLeft = y > 0 && i >= 4 ? pixels[(y - 1) * stride + i - 4] : 0;
      let predictor = 0;
      if (filter === 1) {
        predictor = left;
      } else if (filter === 2) {
        predictor = up;
      } else if (filter === 3) {
        predictor = (left + up) >> 1;
      } else if (filter === 4) {
        const p = left + up - upLeft;
        const pa = Math.abs(p - left);
        const pb = Math.abs(p - up);
        const pc = Math.abs(p - upLeft);
        predictor = pa <= pb && pa <= pc ? left : pb <= pc ? up : upLeft;
      }
      pixels[y * stride + i] = (value + predictor) & 0xff;
    }
    read += stride;
  }
  return {
    width,
    height,
    pixelAt: (x: number, y: number) => Array.from(pixels.subarray(y * stride + x * 4, y * stride + x * 4 + 4)),
  };
}

/** The bounding box of everything that is not the icon's own background. */
function contentBox(image: { width: number; height: number; pixelAt(x: number, y: number): number[] }) {
  const background = image.pixelAt(0, 0);
  let minX = image.width;
  let minY = image.height;
  let maxX = -1;
  let maxY = -1;
  for (let y = 0; y < image.height; y++) {
    for (let x = 0; x < image.width; x++) {
      const [r, g, b, a] = image.pixelAt(x, y);
      const isBackground = a === background[3] && (a === 0 || (r === background[0] && g === background[1] && b === background[2]));
      if (!isBackground) {
        minX = Math.min(minX, x);
        minY = Math.min(minY, y);
        maxX = Math.max(maxX, x);
        maxY = Math.max(maxY, y);
      }
    }
  }
  return { minX, minY, maxX, maxY };
}

describe('PWA install assets (issue #1386)', () => {
  const manifestPath = path.join(projectRoot, 'src/manifest.webmanifest');
  const manifest = JSON.parse(fs.readFileSync(manifestPath, 'utf8'));

  describe('manifest.webmanifest', () => {
    it('declares a stable id, start_url and scope of "/"', () => {
      expect(manifest.id).toBe('/');
      expect(manifest.start_url).toBe('/');
      expect(manifest.scope).toBe('/');
    });

    it('opens in its own standalone window with the Restockroo name', () => {
      expect(manifest.display).toBe('standalone');
      expect(manifest.name).toBe('Restockroo');
      expect(manifest.short_name).toBe('Restockroo');
    });

    it('uses the approved teal theme colour and white background (decision D2)', () => {
      expect(manifest.theme_color).toBe('#0F766E');
      expect(manifest.background_color).toBe('#FFFFFF');
    });

    it('lists a 192 and a 512 px icon with both "any" and "maskable" purposes', () => {
      const bySize = (size: string, purpose: string) =>
        manifest.icons.find((icon: { sizes: string; purpose: string }) =>
          icon.sizes === size && icon.purpose === purpose
        );
      expect(bySize('192x192', 'any')).toBeTruthy();
      expect(bySize('192x192', 'maskable')).toBeTruthy();
      expect(bySize('512x512', 'any')).toBeTruthy();
      expect(bySize('512x512', 'maskable')).toBeTruthy();
    });
  });

  describe('every manifest icon exists at its stated pixel size', () => {
    for (const icon of manifest.icons as { src: string; sizes: string }[]) {
      it(`${icon.src} is a real ${icon.sizes} PNG`, () => {
        const [expectedWidth, expectedHeight] = icon.sizes.split('x').map(Number);
        const filePath = path.join(projectRoot, 'src', icon.src);
        expect(fs.existsSync(filePath)).toBe(true);
        const { width, height } = readPngDimensions(filePath);
        expect(width).toBe(expectedWidth);
        expect(height).toBe(expectedHeight);
      });
    }
  });

  describe('angular.json build assets', () => {
    const angularJson = JSON.parse(
      fs.readFileSync(path.join(projectRoot, 'angular.json'), 'utf8')
    );
    const assets: unknown[] =
      angularJson.projects['inventory-app'].architect.build.options.assets;

    function isCovered(relativeSrcPath: string): boolean {
      return assets.some((entry) => {
        if (typeof entry === 'string') {
          return entry === relativeSrcPath || relativeSrcPath.startsWith(`${entry}/`);
        }
        const asset = entry as { input?: string; glob?: string };
        return typeof asset.input === 'string' && relativeSrcPath.startsWith(`${asset.input}/`);
      });
    }

    it('includes the manifest', () => {
      expect(isCovered('src/manifest.webmanifest')).toBe(true);
    });

    it('includes every icon referenced by the manifest', () => {
      for (const icon of manifest.icons as { src: string }[]) {
        expect(isCovered(`src/${icon.src}`)).toBe(true);
      }
    });

    it('includes the Apple touch icon referenced by index.html', () => {
      expect(isCovered('src/assets/icons/apple-touch-icon-180.png')).toBe(true);
    });
  });

  describe('index.html install metadata', () => {
    const html = fs.readFileSync(path.join(projectRoot, 'src/index.html'), 'utf8');

    it('links the manifest', () => {
      expect(html).toMatch(/<link[^>]*rel="manifest"[^>]*href="manifest\.webmanifest"/);
    });

    it('sets the theme-color to the approved teal', () => {
      expect(html).toMatch(/<meta[^>]*name="theme-color"[^>]*content="#0F766E"/);
    });

    it('links a 180 px Apple touch icon', () => {
      expect(html).toMatch(/<link[^>]*rel="apple-touch-icon"[^>]*href="assets\/icons\/apple-touch-icon-180\.png"/);
      const { width, height } = readPngDimensions(
        path.join(projectRoot, 'src/assets/icons/apple-touch-icon-180.png')
      );
      expect(width).toBe(180);
      expect(height).toBe(180);
    });

    it('declares the app capable of running standalone on iOS and Android, with its title', () => {
      expect(html).toMatch(/<meta[^>]*name="apple-mobile-web-app-capable"[^>]*content="yes"/);
      expect(html).toMatch(/<meta[^>]*name="mobile-web-app-capable"[^>]*content="yes"/);
      expect(html).toMatch(/<meta[^>]*name="apple-mobile-web-app-title"[^>]*content="Restockroo"/);
    });
  });

  describe('icon artwork (decision D1: the vector keeps the symbol\'s shape and colours)', () => {
    const svgPath = path.join(projectRoot, 'src/assets/brand/restockroo-symbol.svg');

    it('keeps a real vector source in the symbol\'s own frame and colours', () => {
      const svg = fs.readFileSync(svgPath, 'utf8');
      expect(svg).toMatch(/viewBox="0 0 81 96"/);
      // A traced <path>, never an embedded bitmap pretending to be a vector.
      expect(svg).toMatch(/<path\b/);
      expect(svg).not.toMatch(/<image\b/);
      const fills = [...svg.matchAll(/fill="([^"]+)"/g)].map((match) => match[1].toUpperCase());
      // The two colours sampled from the original restockroo-symbol.png: body and parcel.
      expect(new Set(fills)).toEqual(new Set(['#02635D', '#A8E7DA']));
    });

    for (const name of ['icon-192-any.png', 'icon-512-any.png']) {
      it(`${name} is drawn on a transparent background`, () => {
        const image = readPngPixels(path.join(projectRoot, 'src/assets/icons', name));
        for (const [x, y] of [[0, 0], [image.width - 1, 0], [0, image.height - 1], [image.width - 1, image.height - 1]]) {
          expect(image.pixelAt(x, y)[3]).toBe(0);
        }
        const box = contentBox(image);
        expect(box.maxY - box.minY).toBeGreaterThan(image.height * 0.5);
      });
    }

    for (const name of ['icon-192-maskable.png', 'icon-512-maskable.png']) {
      it(`${name} has an opaque background and keeps the symbol inside the safe zone`, () => {
        const image = readPngPixels(path.join(projectRoot, 'src/assets/icons', name));
        for (const [x, y] of [[0, 0], [image.width - 1, 0], [0, image.height - 1], [image.width - 1, image.height - 1]]) {
          expect(image.pixelAt(x, y)).toEqual([255, 255, 255, 255]);
        }
        const box = contentBox(image);
        // A maskable icon may be cropped to the central 80%, so nothing may fall outside it.
        const margin = image.width * 0.1;
        expect(box.minX).toBeGreaterThanOrEqual(margin);
        expect(box.minY).toBeGreaterThanOrEqual(margin);
        expect(box.maxX).toBeLessThanOrEqual(image.width - margin);
        expect(box.maxY).toBeLessThanOrEqual(image.height - margin);
        expect(box.maxY - box.minY).toBeGreaterThan(image.height * 0.3);
      });
    }

    it('apple-touch-icon-180.png is fully opaque, because iOS does not composite transparency', () => {
      const image = readPngPixels(path.join(projectRoot, 'src/assets/icons/apple-touch-icon-180.png'));
      expect(image.pixelAt(0, 0)).toEqual([255, 255, 255, 255]);
      for (let y = 0; y < image.height; y += 7) {
        for (let x = 0; x < image.width; x += 7) {
          expect(image.pixelAt(x, y)[3]).toBe(255);
        }
      }
    });

    it('favicon.ico holds a real 16 and 32 px icon', () => {
      const ico = fs.readFileSync(path.join(projectRoot, 'src/favicon.ico'));
      expect(ico.readUInt16LE(0)).toBe(0);
      expect(ico.readUInt16LE(2)).toBe(1);
      const count = ico.readUInt16LE(4);
      expect(count).toBe(2);
      const sizes = [];
      for (let i = 0; i < count; i++) {
        const entry = 6 + i * 16;
        sizes.push(ico[entry]);
        expect(ico.readUInt32LE(entry + 8)).toBeGreaterThan(0);
      }
      expect(sizes.sort((a, b) => a - b)).toEqual([16, 32]);
    });
  });

  describe('staticwebapp.config.json', () => {
    const config = JSON.parse(
      fs.readFileSync(path.join(projectRoot, 'src/staticwebapp.config.json'), 'utf8')
    );

    it('declares the .webmanifest MIME type', () => {
      expect(config.mimeTypes['.webmanifest']).toBe('application/manifest+json');
    });

    it('excludes a missing .webmanifest from the SPA fallback alongside the existing extensions', () => {
      const exclude: string[] = config.navigationFallback.exclude;
      const extensionPattern = exclude.find((pattern) => pattern.startsWith('/*.{'));
      expect(extensionPattern).toBeDefined();
      const extensions = extensionPattern!.replace('/*.{', '').replace('}', '').split(',');
      // The pre-existing deep-link exclusions must survive this change untouched.
      expect(extensions).toEqual(
        expect.arrayContaining(['css', 'js', 'ico', 'png', 'jpg', 'svg', 'json', 'woff', 'woff2', 'ttf'])
      );
      expect(extensions).toContain('webmanifest');
      expect(exclude).toContain('/assets/*');
    });
  });
});
