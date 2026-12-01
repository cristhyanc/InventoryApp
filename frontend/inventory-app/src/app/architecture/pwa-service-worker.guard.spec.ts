import * as fs from 'fs';
import * as path from 'path';
import { Generator, type Config, type Filesystem } from '@angular/service-worker/config';

/**
 * Issue #1388's configuration acceptance criteria for the static-only service worker. Each test
 * reads the real committed file, so a later edit that starts caching runtime configuration, an API
 * or the sign-in callback, or that turns the worker on outside production, fails here.
 *
 * The URL checks run Angular's own manifest `Generator` over `ngsw-config.json`, so a glob is judged
 * exactly as the production build judges it, not by a re-implementation of the glob rules.
 */
const projectRoot = path.resolve(__dirname, '../../..');
const readJson = (relative: string) => JSON.parse(fs.readFileSync(path.join(projectRoot, relative), 'utf8'));

const ngswConfig: Config = readJson('ngsw-config.json');

/**
 * What the build output could contain, including the files that must never be cached. The `/api`
 * candidates are API-shaped paths (an `/api` path segment outside the build's own `/assets` and
 * `/media` folders). The real API is on another host: a controlled page's requests to it can still
 * pass through the worker, and what keeps them out of every cache is that the config has no
 * `dataGroups` and no external `urls` in any asset group, which the tests below assert. Anything an
 * asset group matched would appear in the generated hash table with this file's (fake) hash.
 */
const CANDIDATE_FILES = [
  '/index.html',
  '/favicon.ico',
  '/manifest.webmanifest',
  '/main-ABC123.js',
  '/chunk-XYZ789.js',
  '/polyfills-DEF456.js',
  '/styles-GHI012.css',
  '/media/inter-latin-400-normal-AAAA.woff2',
  '/media/hanken-grotesk-latin-700-normal-BBBB.woff',
  '/assets/icons/icon-192-any.png',
  '/assets/brand/restockroo-symbol.svg',
  '/assets/config.json',
  '/staticwebapp.config.json',
  '/auth',
  '/auth/callback',
  '/api',
  '/api/products',
  '/api/me/access',
  '/v1/api/sales',
  '/business/api/report'
];

/** The files that must never be in any asset group. */
const NEVER_CACHED = (url: string) =>
  url === '/assets/config.json' ||
  url === '/staticwebapp.config.json' ||
  url === '/auth' ||
  url.startsWith('/auth/') ||
  url.includes('/api');

interface GeneratedManifest {
  assetGroups: { name: string; urls: string[]; patterns: string[] }[];
  dataGroups: unknown[];
  navigationUrls: { positive: boolean; regex: string }[];
  hashTable: Record<string, string>;
}

async function generate(config: Config): Promise<GeneratedManifest> {
  const fakeFs: Filesystem = {
    list: async () => CANDIDATE_FILES,
    read: async () => '',
    hash: async (file: string) => `hash-of-${file}`,
    write: async () => undefined
  };
  return (await new Generator(fakeFs, '/').process(config)) as unknown as GeneratedManifest;
}

/** Whether Angular's service worker would treat `url` as an app navigation (its own rule). */
function isNavigationUrl(manifest: GeneratedManifest, url: string): boolean {
  const include = manifest.navigationUrls.filter((rule) => rule.positive);
  const exclude = manifest.navigationUrls.filter((rule) => !rule.positive);
  return (
    include.some((rule) => new RegExp(rule.regex).test(url)) && !exclude.some((rule) => new RegExp(rule.regex).test(url))
  );
}

describe('Static-only service worker configuration (issue #1388)', () => {
  describe('angular.json', () => {
    const build = readJson('angular.json').projects['inventory-app'].architect.build;

    it('enables the service worker in the production configuration only', () => {
      expect(build.configurations.production.serviceWorker).toBe('ngsw-config.json');
      expect(build.options.serviceWorker).toBeUndefined();
      for (const [name, configuration] of Object.entries(build.configurations as Record<string, { serviceWorker?: unknown }>)) {
        if (name !== 'production') {
          expect(configuration.serviceWorker).toBeUndefined();
        }
      }
    });

    it('keeps production as the default build configuration, which the deploy workflows build', () => {
      expect(build.defaultConfiguration).toBe('production');
    });
  });

  describe('ngsw-config.json', () => {
    it('has no dataGroups at all, so no API or other runtime response is ever cached', () => {
      expect('dataGroups' in ngswConfig).toBe(false);
    });

    it('lists only same-origin file patterns, never an external URL', () => {
      for (const group of ngswConfig.assetGroups ?? []) {
        expect(group.resources.urls ?? []).toEqual([]);
        for (const pattern of group.resources.files ?? []) {
          expect(pattern.startsWith('/')).toBe(true);
          expect(pattern).not.toMatch(/api/i);
        }
      }
    });

    it('matches no asset group pattern to config.json, staticwebapp.config.json, /auth or any /api URL', async () => {
      const manifest = await generate(ngswConfig);
      const cached = manifest.assetGroups.flatMap((group) => group.urls);
      expect(cached.filter(NEVER_CACHED)).toEqual([]);
      expect(Object.keys(manifest.hashTable).filter(NEVER_CACHED)).toEqual([]);
    });

    it('still caches the static build: index.html, hashed JS/CSS, the manifest, icons, brand assets and fonts', async () => {
      const manifest = await generate(ngswConfig);
      const cached = manifest.assetGroups.flatMap((group) => group.urls);
      expect(cached).toEqual(
        expect.arrayContaining([
          '/index.html',
          '/favicon.ico',
          '/manifest.webmanifest',
          '/main-ABC123.js',
          '/chunk-XYZ789.js',
          '/polyfills-DEF456.js',
          '/styles-GHI012.css',
          '/media/inter-latin-400-normal-AAAA.woff2',
          '/media/hanken-grotesk-latin-700-normal-BBBB.woff',
          '/assets/icons/icon-192-any.png',
          '/assets/brand/restockroo-symbol.svg'
        ])
      );
    });

    it('would catch a group that did match config.json (the check above is not vacuous)', async () => {
      const broken: Config = {
        ...ngswConfig,
        assetGroups: [...(ngswConfig.assetGroups ?? []), { name: 'bad', resources: { files: ['/assets/**'] } }]
      };
      const manifest = await generate(broken);
      expect(manifest.assetGroups.flatMap((group) => group.urls)).toContain('/assets/config.json');
    });

    it('never answers the sign-in callback from the cache: /auth and /auth/** are not navigation URLs', async () => {
      expect(ngswConfig.navigationUrls).toEqual(expect.arrayContaining(['!/auth', '!/auth/**']));
      const manifest = await generate(ngswConfig);
      expect(isNavigationUrl(manifest, '/auth')).toBe(false);
      expect(isNavigationUrl(manifest, '/auth/callback')).toBe(false);
      // Ordinary deep links still open from the cached shell.
      expect(isNavigationUrl(manifest, '/dashboard')).toBe(true);
      expect(isNavigationUrl(manifest, '/products/12/edit')).toBe(true);
      expect(isNavigationUrl(manifest, '/authors')).toBe(true);
    });
  });

  describe('staticwebapp.config.json', () => {
    const config = readJson('src/staticwebapp.config.json');
    const NO_CACHE_ROUTES = ['/ngsw-worker.js', '/ngsw.json', '/index.html', '/manifest.webmanifest'];

    it('serves the worker, its manifest, index.html and the web manifest with Cache-Control: no-cache', () => {
      for (const route of NO_CACHE_ROUTES) {
        const rule = (config.routes as { route: string; headers?: Record<string, string> }[]).find((r) => r.route === route);
        expect(rule).toBeDefined();
        expect(rule!.headers?.['Cache-Control']).toBe('no-cache');
      }
    });

    it('puts no earlier rule in front of those routes that could match them first', () => {
      const routes = config.routes as { route: string }[];
      const toRegex = (route: string) =>
        new RegExp(`^${route.replace(/[.+^${}()|[\]\\]/g, '\\$&').replace(/\*/g, '.*')}$`);
      for (const target of NO_CACHE_ROUTES) {
        const index = routes.findIndex((r) => r.route === target);
        const shadowing = routes.slice(0, index).filter((r) => toRegex(r.route).test(target));
        expect(shadowing).toEqual([]);
      }
    });

    it('keeps the SPA fallback and the #1386 exclusions unchanged', () => {
      expect(config.navigationFallback.rewrite).toBe('/index.html');
      expect(config.navigationFallback.exclude).toEqual([
        '/assets/*',
        '/*.{css,js,ico,png,jpg,svg,json,webmanifest,woff,woff2,ttf}'
      ]);
      expect(config.mimeTypes['.webmanifest']).toBe('application/manifest+json');
    });
  });

  describe('app.config.ts', () => {
    it('registers the worker through the dev-mode-aware provider', () => {
      const source = fs.readFileSync(path.join(projectRoot, 'src/app/app.config.ts'), 'utf8');
      expect(source).toMatch(/provideRestockrooServiceWorker\(\)/);
      expect(source).not.toMatch(/provideServiceWorker\(/);
    });
  });
});
