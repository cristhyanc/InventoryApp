import * as fs from 'fs';
import * as path from 'path';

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
