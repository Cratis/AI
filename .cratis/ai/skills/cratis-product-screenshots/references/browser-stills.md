# Capture a browser still

Chronicle Workbench in the browser is served by the Chronicle server at the root of its HTTPS address. It is a different product surface from the terminal Workbench in the Cratis CLI; a shot of one does not illustrate the other.

Who may drive a browser, and with which identity, is set by the `browser` rule (all profiles). A kept capture script run against a container the script started is repository automation; exploring the UI to find the state is delegated as that rule says.

## Shot script

Use Playwright with a fresh context, a fixed viewport and a device scale factor of 2. The viewport sets the layout width in CSS pixels; the scale factor doubles the saved pixel density without changing the layout, so a 1440 by 900 viewport saves a 2880 by 1800 image.

```js
import { chromium } from 'playwright';

const browser = await chromium.launch();
try {
    const context = await browser.newContext({
        viewport: { width: 1440, height: 900 },
        deviceScaleFactor: 2,
        locale: 'en-US',
        colorScheme: 'dark',
        ignoreHTTPSErrors: true,
    });
    const page = await context.newPage();
    await page.goto(process.env.SHOT_URL);
    await signIn(page);
    await page.getByText(process.env.SHOT_PROOF_TEXT).first().waitFor();
    await page.screenshot({ path: process.env.SHOT_OUT, animations: 'disabled' });
    await context.close();
} finally {
    await browser.close();
}
```

- `ignoreHTTPSErrors` is there because the development image serves a self-signed certificate. Set it only in a script whose URL is the loopback address of the container the script started; anywhere else it hides a real certificate problem.
- **Wait for the proof, not for time.** `waitFor()` returns when the element is visible and fails on timeout, so a page that never reaches the claimed state produces an error instead of a plausible image. Wait on text or a role that only the claimed state shows, such as the seeded observer's name beside its state.
- **`signIn` is the publishing project's function.** An unauthenticated visit lands on the Workbench sign-in page. Use the local account that Chronicle's Workbench documentation gives for the development image, only on the script's own container, and pass the user name and password in through environment variables. Find the form fields by their visible labels or placeholders on the running page; do not guess selectors.
- **Navigate the way a user does:** choose the seeded store and namespace, then the view. Take locators from the running page, and expect them to change between releases; a locator that stops matching is the signal to review the shot, not to loosen the wait.
- **Frame the claim.** Pass `clip: { x, y, width, height }` to `page.screenshot`, or call `screenshot` on a locator, to keep only the region that proves the claim. Pass `mask: [locator]` to cover a region that must not be published; a masked shot is still reviewed in full.
- `colorScheme` and `locale` fix the browser's preferred color scheme and language, so a page that follows them renders the same on every machine. Use one setting for the whole set.

## After the capture

- Check the saved pixel size matches viewport times scale factor.
- A fresh context holds no cookies or storage from a personal browser profile, and closing it discards the session. Never point the script at a personal profile directory.
- Write output under the scratch directory, then continue with [publication review](publication-review.md).
