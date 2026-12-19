# Live UI test (mandatory)

NICON staff are not technical. A change to a screen or a business flow is done only after a live test through the UI, in a real browser, on the Compose stack. A passing API call, integration test or E2E run does not replace it.

- Do every step under test by clicking and typing, from the menu to the final confirmation. Never call the API, patch the database or set session cookies to perform or skip a step. An API call may only create data that the flow under test does not create.
- Sign in on the login page with the seeded account of the real actor.
- Walk the whole flow: create, edit, cancel, delete, the blocked and error paths, and what the next actor sees. Confirm that each screen and the stored result agree.
- Check desktop width and 390px. Read the browser console and the failed requests.
- Judge each screen as a first-time user: the next action is obvious, labels are plain Vietnamese and no step needs a developer's knowledge. Fix what fails before you call the change done.
- Fix the UI in the same task when the live test shows it is poor, even where the request did not name it: spacing that is too tall or uneven, a screen that is crowded or noisy, a control that is hard to find or to use, a form that is open for editing when the user only wants to read. Prefer a calm default (a compact read-only view, details on demand, an explicit Edit button) over a page full of open inputs. Re-run the live test after each fix, at desktop width and at 390px, and say in the reply what you changed and why.
- Report the steps walked and their result in the final reply and in the PR Evidence section. If the live test cannot run, report the change as unverified.
