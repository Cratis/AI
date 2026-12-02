# Observe a React frontend

Use this reference in the React frontend workspace, independent of which SDK hosts the backend. Example names are illustrative; use the component's real props and accessible names.

- [Storybook preview, Docs, interactions and test run](typescript-storybook.md) — the default for reusable components. Start with Preview, then Story with a play function. A story that renders offline and passes in the browser runner proves the interaction, not backend behavior.
- [Native keyboard checks and live submission](typescript-browser.md) — use browser-driven keys for actual Tab order or held-key behavior. Use the authenticated application only when the proof needs the live page, such as a command's result appearing without a reload.

Not supported by a story: real command acceptance or live query delivery — do those checks against the owning application instead. For Arc server tests, use `cratis-specifications-exercise-backend`; for view-model decisions, use `cratis-specifications-test-application-ui`.
