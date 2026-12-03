import { throwawayBusinessPrefix } from '../fixtures/dataFactory';
import { axeBuilder, expect, test, trackConsoleErrors, type APIRequestContext, type Page } from '../fixtures/test';

type PromotionSummary = {
  id: string;
  title: string;
  businessName: string;
  categoryId: string;
  categoryName: string;
};

// The owner's entitlement reaches the feed a few seconds later (members events through the outbox).
const visibility = { timeout: 30_000 };
const noResultsQuery = 'auto-zzz-sin-resultados';

async function expectNoViolations(page: Page): Promise<void> {
  expect((await axeBuilder(page).analyze()).violations).toEqual([]);
}

/** What the search ignores: case and accents ("Panadería" → "panaderia"). */
function searchKey(text: string): string {
  return text.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase();
}

/** The environment's own promotions (seed data), not the throwaway ones other tests publish and delete meanwhile. */
async function stablePromotions(member: APIRequestContext): Promise<PromotionSummary[]> {
  const response = await member.get('v1/promotions', { params: { limit: 50 } });
  expect(response.status()).toBe(200);
  const { content } = (await response.json()) as { content: PromotionSummary[] };
  return content.filter((promotion) => !promotion.businessName.startsWith(throwawayBusinessPrefix));
}

/**
 * Every stable promotion (all the feed's pages): with the capacity seed (spec 23: 140 promotions sharing four titles)
 * the first page alone may hold no promotion with a unique title.
 */
async function allStablePromotions(member: APIRequestContext): Promise<PromotionSummary[]> {
  const all: PromotionSummary[] = [];
  for (let offset = 0; ; offset += 50) {
    const response = await member.get('v1/promotions', { params: { offset, limit: 50 } });
    expect(response.status()).toBe(200);
    const { content, metadata } = (await response.json()) as {
      content: PromotionSummary[];
      metadata: { pagination: { total: number } };
    };
    all.push(...content.filter((promotion) => !promotion.businessName.startsWith(throwawayBusinessPrefix)));
    if (content.length === 0 || offset + 50 >= metadata.pagination.total) {
      return all;
    }
  }
}

/** "Vence el 1 de ene de 2027": the expiry's day and year in Buenos Aires, where the app shows dates. */
function expiryText(expiresAt: Date): RegExp {
  const parts = new Intl.DateTimeFormat('en-US', {
    timeZone: 'America/Argentina/Buenos_Aires',
    day: 'numeric',
    year: 'numeric',
  }).formatToParts(expiresAt);
  const part = (type: string) => parts.find((item) => item.type === type)?.value ?? '';
  return new RegExp(`^Vence el ${part('day')} de \\S+ de ${part('year')}$`);
}

function searchBox(page: Page) {
  return page.getByRole('searchbox', { name: 'Buscar promociones' });
}

// Spec 15 (promotion discovery), web task 2: the member home's feed on `/` (search `?q=`, category chips `?categoria=`)
// and `/promociones/:promotionId`. Listing and filtering read the environment's promotions as the automation member;
// opening a detail counts a view, so that test publishes its own promotion from a throwaway business.
test.describe('promotion discovery', () => {
  test(
    'lists the promotions on the member home',
    { tag: ['@smoke', '@regression', '@readonly', '@backend'] },
    async ({ memberPage, memberRequest, env }) => {
      const [first] = await stablePromotions(memberRequest);
      test.skip(!first, `No visible promotions in ${env.name}`);
      const consoleErrors = trackConsoleErrors(memberPage, env);

      await memberPage.goto('/');

      await expect(memberPage.getByRole('heading', { level: 1, name: /^Hola, / })).toBeVisible();
      await expect(memberPage.getByRole('heading', { level: 2, name: 'Promociones' })).toBeVisible();
      await expect(searchBox(memberPage)).toBeVisible();
      await expect(memberPage.getByRole('group', { name: 'Rubros' })).toBeVisible();
      await expect(memberPage.getByRole('button', { name: 'Todas', exact: true })).toHaveAttribute(
        'aria-pressed',
        'true',
      );
      await expect(memberPage.getByRole('article').first()).toBeVisible();
      await expect(memberPage.getByText(/^Mostrando \d+( de \d+)? promoci(ón|ones)$/)).toBeVisible();
      await expectNoViolations(memberPage);
      expect(consoleErrors).toEqual([]);
    },
  );

  test(
    'filters by category and searches ignoring case and accents, kept in the URL',
    { tag: ['@regression', '@readonly', '@backend'] },
    async ({ memberPage, memberRequest, env }) => {
      const promotions = await allStablePromotions(memberRequest);
      // A title only one promotion has (the page shows it once), preferably of a business whose name has accents.
      const unique = promotions.filter((item) => promotions.filter((other) => other.title === item.title).length === 1);
      const target =
        unique.find((item) => searchKey(item.businessName) !== item.businessName.toLowerCase()) ?? unique[0];
      test.skip(!target, `No visible promotions in ${env.name}`);
      if (!target) {
        return;
      }
      const consoleErrors = trackConsoleErrors(memberPage, env);
      await memberPage.goto('/');

      const chip = memberPage.getByRole('button', { name: target.categoryName, exact: true });
      await chip.click();
      await expect(chip).toHaveAttribute('aria-pressed', 'true');
      await expect(memberPage).toHaveURL((url) => url.searchParams.get('categoria') === target.categoryId);
      // The target may be on a later page of a busy category; the search below finds it.
      await expect(memberPage.getByRole('article').first()).toBeVisible();
      await expect(memberPage.getByRole('article').filter({ hasNotText: target.categoryName })).toHaveCount(0);

      // Accent-insensitive and case-insensitive: "PANADERIA" finds "Panadería".
      const query = searchKey(target.businessName).toUpperCase();
      await searchBox(memberPage).fill(query);
      await expect(memberPage).toHaveURL(
        (url) => url.searchParams.get('q') === query && url.searchParams.get('categoria') === target.categoryId,
      );
      await expect(memberPage.getByRole('article').filter({ hasNotText: target.businessName })).toHaveCount(0);
      await expect(memberPage.getByRole('link', { name: target.title })).toBeVisible();
      await memberPage.getByRole('button', { name: 'Todas', exact: true }).click();
      await expect(memberPage).toHaveURL(
        (url) => !url.searchParams.has('categoria') && url.searchParams.get('q') === query,
      );
      await expect(memberPage.getByRole('link', { name: target.title })).toBeVisible();

      // A shared link restores the search.
      await memberPage.goto(`/?q=${encodeURIComponent(searchKey(target.title))}`);
      await expect(searchBox(memberPage)).toHaveValue(searchKey(target.title));
      await expect(memberPage.getByRole('link', { name: target.title })).toBeVisible();

      await searchBox(memberPage).fill(noResultsQuery);
      await expect(memberPage.getByText(`No encontramos resultados para "${noResultsQuery}".`)).toBeVisible();
      await expectNoViolations(memberPage);
      await memberPage.getByRole('button', { name: 'Ver todas las promociones' }).click();
      await expect(memberPage).toHaveURL((url) => url.pathname === '/' && url.search === '');
      await expect(searchBox(memberPage)).toHaveValue('');
      await expect(memberPage.getByRole('article').first()).toBeVisible();
      expect(consoleErrors).toEqual([]);
    },
  );

  test(
    'tells that a missing promotion is no longer available',
    { tag: ['@regression', '@readonly', '@backend'] },
    async ({ memberPage, env }) => {
      const consoleErrors = trackConsoleErrors(memberPage, env, [
        { path: '/api/v1/promotions/auto-missing', status: 404 },
      ]);

      await memberPage.goto('/promociones/auto-missing');

      await expect(
        memberPage.getByRole('heading', { level: 1, name: 'Esta promoción ya no está disponible' }),
      ).toBeVisible();
      await expect(memberPage.getByText('Puede que haya vencido o que el comercio la haya quitado.')).toBeVisible();
      await expectNoViolations(memberPage);
      expect(consoleErrors).toEqual([]);
    },
  );

  test(
    'sends members without a plan to the plans, and opens a promotion from the feed',
    { tag: ['@regression', '@backend'] },
    async ({ adminRequest, dataFactory, memberPage, memberRequest, pageAs, env }) => {
      // A long flow that also waits for the owner's access to reach the feed.
      test.slow();
      // A member without a plan first; then the same member becomes a business owner and publishes.
      const member = await dataFactory.member();
      const visitor = await pageAs(member);
      await visitor.goto('/');
      await expect(
        visitor.getByRole('heading', { level: 1, name: /Te damos la bienvenida a Club Libertador$/ }),
      ).toBeVisible();
      await expect(visitor.getByRole('region', { name: 'Cómo funciona' })).toBeVisible();
      await expect(
        visitor.getByRole('main').getByRole('link', { name: /^(Ver planes|Empezar con un mes gratis)$/ }),
      ).toHaveAttribute('href', '/planes');
      await expect(visitor.getByRole('heading', { level: 2, name: 'Promociones' })).toHaveCount(0);
      await visitor.goto('/promociones/auto-missing');
      await expect(visitor).toHaveURL(/\/planes$/);

      const owner = await dataFactory.businessOwner(adminRequest, member);
      const token = owner.displayName.slice('Auto '.length);
      const title = `Merienda para dos ${token}`;
      const expiresAt = new Date(Date.now() + 30 * 24 * 60 * 60_000);
      const published = await owner.request.post('v1/businesses/me/promotion', {
        data: {
          title,
          description: 'Mostrando la credencial del club.\nVálido de lunes a sábado.',
          expiresAt: expiresAt.toISOString(),
        },
      });
      expect(published.status()).toBe(201);
      const { id } = ((await published.json()) as { content: { id: string } }).content;
      await expect.poll(async () => (await memberRequest.get(`v1/promotions/${id}`)).status(), visibility).toBe(200);

      const consoleErrors = trackConsoleErrors(memberPage, env);
      await memberPage.goto(`/?q=${encodeURIComponent(token)}`);
      await memberPage.getByRole('link', { name: title }).click();

      await expect(memberPage).toHaveURL(new RegExp(`/promociones/${id}$`));
      await expect(memberPage.getByRole('heading', { level: 1, name: title })).toBeVisible();
      await expect(memberPage).toHaveTitle(`${title} · Club Libertador`);
      await expect(memberPage.getByText(owner.business.categoryName, { exact: true })).toBeVisible();
      await expect(memberPage.getByText(expiryText(expiresAt))).toBeVisible();
      await expect(memberPage.getByText('Válido de lunes a sábado.', { exact: false })).toBeVisible();
      await expect(memberPage.getByRole('heading', { name: 'Presentá tu credencial' })).toBeVisible();
      await expect(memberPage.getByRole('heading', { level: 2, name: owner.business.name })).toBeVisible();
      const map = memberPage.getByRole('link', {
        name: /^Av\. San Martín 123, Libertador San Martín \(abrir en Google Maps\)$/,
      });
      await expect(map).toHaveAttribute(
        'href',
        /^https:\/\/www\.google\.com\/maps\/search\/\?api=1&query=Av\.%20San%20Mart/,
      );
      await expect(map).toHaveAttribute('target', '_blank');
      await expect(memberPage.getByRole('link', { name: 'Llamar al +54 343 491-0000' })).toHaveAttribute(
        'href',
        'tel:+543434910000',
      );
      await expect(memberPage.getByRole('heading', { name: 'Horarios' })).toBeVisible();
      await expect(memberPage.getByText('8 a 13 y 16 a 20')).toBeVisible();
      await expectNoViolations(memberPage);

      await memberPage.getByRole('link', { name: 'Volver a las promociones' }).click();
      await expect(memberPage).toHaveURL((url) => url.pathname === '/');
      expect(consoleErrors).toEqual([]);
    },
  );
});
