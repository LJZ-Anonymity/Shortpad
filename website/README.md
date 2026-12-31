# Shortpad website

The site is plain HTML, CSS and JavaScript. To preview locally, run
`python -m http.server 8000 --directory website` from the repository root,
then open `http://localhost:8000`. The full market lives at `/plugins/`.

The Pages workflow copies the public plugin registry index at deployment time.
It runs when website files change, on demand, and daily. The checked-in
`index.json` is a local preview snapshot. New plugins use a fallback icon until
an icon is added under `assets` and mapped by ID in `market.js`.

In repository Settings → Pages, set the source to GitHub Actions. The
`Publish website` workflow deploys the `website` directory to GitHub Pages.
The wheel graphic is an interaction illustration.

Run the website checks from the repository root with:

```sh
node --test website/tests/*.test.cjs
```

The catalog checks validate release links against the plugin repository and
exclude revoked releases. Installation and host compatibility checks remain
the responsibility of the Shortpad application.
