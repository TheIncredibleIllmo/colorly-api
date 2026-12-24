# Workflow: Painting projects

A project is a miniature or an army: a name, notes, and up to 50 steps in order. Each step has a stage (Primer, Basecoat, Shade, Layer, Highlight, Detail, Varnish or Other), a note, a tick for "done", and one to six paints in order, or one of your recipes. Projects are private, and one person can have 100.

- **Saving replaces everything**, the steps included (`PUT /projects/{id}`), so ticking a step sends the whole project. The order is the order of the list sent.
- **Someone else's project is 404**, for an Admin too.
- **A paint or recipe that is gone** leaves its step in place without a name, so the plan keeps its shape. That is why the API also accepts a step with no paint; the form asks for at least one.
- **The list** (`GET /projects`) gives each project's step count, how many are done, its colors and its first photo (`coverPhotoId`), so a card needs no second call.

## Photos

A project can have 6 photos: the model as it goes, or a reference to paint from. On each, up to 12 colors can be picked, and each color can keep the paint chosen for it.

| Route | Does |
|---|---|
| `POST /projects/{id}/photos` | Adds a photo (JPEG, PNG or WebP, 1 KB to 8 MB) and answers the project. `409` when it already has 6 |
| `GET /projects/{id}/photos/{photoId}/{size}` | The picture: `sm` (480 pixels on its longest side) or `lg` (1600) |
| `PUT /projects/{id}/photos/{photoId}/colors` | Replaces the picked colors: a point (`x`, `y`, from 0 to 1 of the width and height), a hex code and, if chosen, a paint |
| `DELETE /projects/{id}/photos/{photoId}` | Deletes the photo and its colors |

- **Private.** Only the owner can read a photo, with their sign-in; for anyone else, an Admin too, it is `404`. The pictures are in their own container (`project-photos`), which the open `GET /media` does not serve, and the answer says not to keep a copy (`no-store`).
- **Nothing hidden in the file is kept.** The API draws the picture again as WebP, so the place and the device a phone writes in a photo are lost.
- **They really go.** Deleting a photo or a project, or erasing the account, deletes the pictures too.
- The color is read in the browser; the API only stores the result. The closest paints come from [`POST /paints/match-colors`](color-ideas.md#color-wheel).
- Code: `Features/Projects/*ProjectPhoto*.cs`, `Common/ProjectPhotos/`, tables `ProjectPhotos` and `ProjectPhotoColors`.
