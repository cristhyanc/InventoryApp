import * as fs from 'fs';
import * as path from 'path';

const projectRoot = path.resolve(__dirname, '../../../..');
const readJson = (relative: string) => JSON.parse(fs.readFileSync(path.join(projectRoot, relative), 'utf8'));

interface StaticWebAppRoute {
  route: string;
  headers?: Record<string, string>;
  rewrite?: string;
  redirect?: string;
  allowedRoles?: string[];
}

/**
 * How the public feedback page is hosted (issue #1412): Static Web Apps sends
 * `Referrer-Policy: no-referrer` for every `/feedback/*` address, so the token in the address bar
 * is never sent on as a referrer, and the service worker still caches no runtime response, so no
 * lookup or submission is ever kept on the device.
 */
describe('feedback page hosting (issue #1412)', () => {
  const config = readJson('src/staticwebapp.config.json') as {
    routes: StaticWebAppRoute[];
    navigationFallback: { rewrite: string; exclude: string[] };
  };

  it('sends Referrer-Policy: no-referrer for /feedback/*, and does nothing else to it', () => {
    const rules = config.routes.filter((rule) => rule.route.startsWith('/feedback'));

    expect(rules).toEqual([{ route: '/feedback/*', headers: { 'Referrer-Policy': 'no-referrer' } }]);
  });

  it('declares no earlier rule that would match /feedback/* first and stop the header', () => {
    const index = config.routes.findIndex((rule) => rule.route === '/feedback/*');
    const earlier = config.routes.slice(0, index).map((rule) => rule.route);

    expect(earlier.some((route) => route === '/*' || route === '*' || route.startsWith('/feedback'))).toBe(false);
  });

  it('still serves index.html for a /feedback deep link, so a refresh works', () => {
    expect(config.navigationFallback.rewrite).toBe('/index.html');
    expect(config.navigationFallback.exclude.some((pattern) => pattern.startsWith('/feedback'))).toBe(false);
  });

  it('keeps the service worker free of dataGroups, so no API answer is cached', () => {
    expect('dataGroups' in readJson('ngsw-config.json')).toBe(false);
  });
});
