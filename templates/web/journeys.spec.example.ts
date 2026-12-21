import { expect, test, type Page } from '@playwright/test';

// The few journeys that must never break, through the real screens, API and database (Klynt's docs/verification/web.md).
// These drive the starter's example module, Orders: replace them with the project's own, keeping the kinds:
// the main create, a refusal that shows its reason, a state change (it needs the CSRF header), and another person's data.
// Select by role and label, as a person finds things. dev.ps1 creates the accounts user and admin with this password.
const password = 'throwaway-database-only';

async function signIn(page: Page, username: 'user' | 'admin') {
  await page.goto('/sign-in');
  await page.getByLabel('Username').fill(username);
  await page.getByLabel('Password').fill(password);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('heading', { name: 'New order' })).toBeVisible();
}

async function placeOrder(page: Page, reference: string) {
  await page.getByLabel('Reference').fill(reference);
  await page.getByLabel('Quantity').fill('2');
  await page.getByRole('button', { name: 'Place order' }).click();
  await expect(page.getByRole('heading', { name: `Order ${reference}` })).toBeVisible();
}

test('a person places an order and sees it', async ({ page }) => {
  await signIn(page, 'user');
  await placeOrder(page, `A-${Date.now()}`);
  await expect(page.getByRole('status')).toHaveText('Placed');
});

test('an order without a reference is refused, with the reason at the field', async ({ page }) => {
  await signIn(page, 'user');
  await page.getByRole('button', { name: 'Place order' }).click();
  await expect(page.getByRole('alert')).toContainText('must not be empty');
  await expect(page.getByRole('heading', { name: 'New order' })).toBeVisible();
});

test('a person cancels their order', async ({ page }) => {
  await signIn(page, 'user');
  await placeOrder(page, `C-${Date.now()}`);
  await page.getByRole('button', { name: 'Cancel order' }).click();
  await expect(page.getByRole('status')).toHaveText('Cancelled');
});

test("another person's order is not shown", async ({ page }) => {
  await signIn(page, 'admin');
  await placeOrder(page, `B-${Date.now()}`);
  const url = page.url();

  await page.context().clearCookies();
  await signIn(page, 'user');
  await page.goto(url);
  await expect(page.getByRole('heading', { name: 'Order not found' })).toBeVisible();
});
