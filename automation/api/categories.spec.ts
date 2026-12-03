import { expect, test } from '../fixtures/test';

type Category = { id: string; name: string; sortOrder: number };

// Spec 12 (categories and seed data).
test.describe('categories API', () => {
  test(
    'lists the categories to a signed-in member, in order',
    { tag: ['@smoke', '@readonly', '@backend'] },
    async ({ memberRequest }) => {
      const response = await memberRequest.get('v1/categories');

      expect(response.status()).toBe(200);
      const cacheControl = response.headers()['cache-control'] ?? '';
      expect(cacheControl).toContain('private');
      expect(cacheControl).toContain('max-age=300');
      const { content } = (await response.json()) as { content: Category[] };
      expect(content.length).toBeGreaterThanOrEqual(1);
      for (const category of content) {
        expect(category).toEqual({ id: expect.any(String), name: expect.any(String), sortOrder: expect.any(Number) });
      }
      const order = content.map((category) => category.sortOrder);
      expect(order).toEqual([...order].sort((a, b) => a - b));
    },
  );

  test('answers 401 without a token', { tag: ['@smoke', '@readonly', '@backend'] }, async ({ request }) => {
    const response = await request.get('v1/categories');

    expect(response.status()).toBe(401);
    expect(await response.json()).toEqual({ errors: [expect.objectContaining({ code: 'unauthorized' })] });
  });

  test(
    'answers 403 when a member who is not an admin creates one',
    { tag: ['@regression', '@backend'] },
    async ({ memberRequest, dataFactory }) => {
      const response = await memberRequest.post('v1/admin/categories', {
        data: { name: dataFactory.id('cat').slice(0, 40), sortOrder: 999 },
      });

      expect(response.status()).toBe(403);
      expect(await response.json()).toEqual({ errors: [expect.objectContaining({ code: 'admin_required' })] });
    },
  );

  test(
    'creates, renames and deletes a category as an admin',
    { tag: ['@regression', '@backend'] },
    async ({ adminRequest, memberRequest, dataFactory }) => {
      const category = await dataFactory.category(adminRequest);
      expect(category.name).toMatch(/^auto-/);

      const duplicate = await adminRequest.post('v1/admin/categories', {
        data: { name: category.name.toUpperCase(), sortOrder: category.sortOrder },
      });
      expect(duplicate.status()).toBe(409);
      expect(await duplicate.json()).toEqual({ errors: [expect.objectContaining({ code: 'category_name_taken' })] });

      const renamed = `${category.name.slice(0, 36)}-ren`;
      const update = await adminRequest.put(`v1/admin/categories/${category.id}`, {
        data: { name: renamed, sortOrder: category.sortOrder },
      });
      expect(update.status()).toBe(200);
      expect(((await update.json()) as { content: Category }).content).toEqual({ ...category, name: renamed });

      const deletion = await adminRequest.delete(`v1/admin/categories/${category.id}`);
      expect(deletion.status()).toBe(204);
      const missing = await adminRequest.delete(`v1/admin/categories/${category.id}`);
      expect(missing.status()).toBe(404);
      expect(await missing.json()).toEqual({ errors: [expect.objectContaining({ code: 'category_not_found' })] });
      const list = (await (await memberRequest.get('v1/categories')).json()) as { content: Category[] };
      expect(list.content.map((item) => item.id)).not.toContain(category.id);
    },
  );
});
