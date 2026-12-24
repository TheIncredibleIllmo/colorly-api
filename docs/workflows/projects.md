# Workflow: Painting projects

A project is a miniature or an army: a name, notes, and up to 50 steps in order. Each step has a stage (Primer, Basecoat, Shade, Layer, Highlight, Detail, Varnish or Other), a note, a tick for "done", and one to six paints in order, or one of your recipes. Projects are private, and one person can have 100.

- **Saving replaces everything**, the steps included (`PUT /projects/{id}`), so ticking a step sends the whole project. The order is the order of the list sent.
- **Someone else's project is 404**, for an Admin too.
- **A paint or recipe that is gone** leaves its step in place without a name, so the plan keeps its shape. That is why the API also accepts a step with no paint; the form asks for at least one.
- **The list** (`GET /projects`) gives each project's step count, how many are done and its colors, so a card needs no second call.
- **Not built:** photos of the miniature. They would need storage, a size limit and a way to remove them when an account is erased.
