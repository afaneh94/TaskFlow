import { Browser, expect, Page, test } from '@playwright/test';

/**
 * Critical journey: sign in -> open a board -> create a task -> move it -> see the change in the activity feed,
 * while a teammate watching the same board in another browser receives it live over SignalR.
 * Relies on the Development seed data (demo@ and alex@ are both members of "Website Redesign").
 */
const PASSWORD = 'Demo123!';
const PROJECT = 'Website Redesign';

async function signIn(page: Page, email: string): Promise<void> {
  await page.goto('/login');
  await page.getByLabel('Email').fill(email);
  await page.getByLabel('Password', { exact: true }).fill(PASSWORD);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page).toHaveURL(/\/dashboard$/);
}

async function openBoard(page: Page): Promise<void> {
  await page.getByRole('link', { name: 'Projects', exact: true }).click();
  await page.getByText(PROJECT, { exact: true }).first().click();
  await expect(page.getByRole('heading', { name: PROJECT })).toBeVisible();
  await expect(page.getByTestId('live-status')).toHaveText(/Live/);
}

async function newSignedInPage(browser: Browser, email: string): Promise<Page> {
  const context = await browser.newContext();
  const page = await context.newPage();
  await signIn(page, email);
  await openBoard(page);
  return page;
}

test('sign in, create and move a task, and a teammate sees it live', async ({ browser }) => {
  const title = `E2E task ${Date.now()}`;
  const demo = await newSignedInPage(browser, 'demo@taskflow.dev');
  const alex = await newSignedInPage(browser, 'alex@taskflow.dev');

  // Create a task in "To do".
  await demo.getByRole('button', { name: 'New task' }).click();
  await demo.getByLabel('Title').fill(title);
  await demo.getByRole('button', { name: 'Create' }).click();
  const todo = demo.locator('section[data-status="Todo"]');
  await expect(todo.getByText(title)).toBeVisible();

  // The teammate's board updates without a reload.
  await expect(alex.locator('section[data-status="Todo"]').getByText(title)).toBeVisible();

  // Move it to "In progress" from the editor.
  await todo.getByText(title).click();
  await demo.getByRole('combobox', { name: 'Status' }).click();
  await demo.getByRole('option', { name: 'In progress' }).click();
  await demo.getByRole('button', { name: 'Save' }).click();
  await expect(demo.locator('section[data-status="InProgress"]').getByText(title)).toBeVisible();
  await expect(alex.locator('section[data-status="InProgress"]').getByText(title)).toBeVisible();

  // The audit trail records who did what.
  await demo.getByRole('button', { name: 'Activity' }).click();
  const feed = demo.getByRole('list', { name: 'Project activity' });
  await expect(feed.getByText(`moved “${title}” from To do to In progress`)).toBeVisible();
  await expect(feed.getByText(`created “${title}” in To do`)).toBeVisible();

  // Clean up so the demo board stays tidy.
  await demo.locator('section[data-status="InProgress"]').getByText(title).click();
  await demo.getByRole('button', { name: 'Delete' }).click();
  await demo.getByRole('button', { name: 'Delete' }).last().click();
  await expect(demo.locator('.board').getByText(title)).toHaveCount(0);
  await expect(alex.locator('.board').getByText(title)).toHaveCount(0);
});

test('session survives a reload via the refresh cookie and ends on sign out', async ({ page }) => {
  await signIn(page, 'demo@taskflow.dev');

  await page.reload();
  await expect(page).toHaveURL(/\/dashboard$/);
  await expect(page.getByRole('button', { name: /Demo User/ })).toBeVisible();

  await page.getByRole('button', { name: /Demo User/ }).click();
  await page.getByRole('menuitem', { name: 'Sign out' }).click();
  await expect(page).toHaveURL(/\/login/);

  await page.goto('/dashboard');
  await expect(page).toHaveURL(/\/login/);
});
