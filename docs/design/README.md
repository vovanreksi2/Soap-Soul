# Working with the design canvas

The mockups live on one Claude Design canvas, «Soap and Soul Mobile App»:
https://claude.ai/artifact/EjBQycYcqsuvRK6GbFMU1i (a page is `#page-<name with dashes>`). The canvas is the source; the
files in this folder are exports of some of its pages. Wording follows [`vocabulary.md`](vocabulary.md), which wins
over any page.

## The link is the latest version

A link to the canvas or one of its pages means "use the canvas as it is now". The owner does not need to ask for an
update.

1. Read the canvas again, every time a link is given or a task depends on a page: `list_files` on the link (an artifact
   made from a type; each page is `project/<page>.dc.html`), then `read_file` for the pages you need. Never work from a
   copy read earlier in the conversation or from this folder without checking it first.
2. Compare: `sha256sum` of the export here against the `sha256` that `list_files` gives for its page (table below).
   - Same: the export is current; go on.
   - Different: say what changed on the page, then copy the page over the export byte for byte (`read_file` with
     `paths` saves it as a file) in the same change as the code that follows it. Shared files (`support.js`,
     `_ds/…/styles.css`) are compared and copied the same way.
3. A page that is not exported here (Picker, Ingredients, Packs, Vocabulary) is read straight from the canvas.
4. The code follows the page, except where the page's design doc lists a decision that overrides it, and except for
   wording: a page word that `vocabulary.md` retires is reported to the owner as a fix for the canvas, not copied.

The canvas is changed only on the canvas, by the owner in Claude Design. Do not publish to it from a coding session
unless the owner asks; a change wanted on the canvas is proposed to the owner in words.

## Pages

| Canvas page (`project/….dc.html`) | Export here | Notes |
|---|---|---|
| Soap and Soul v4 | `soap-and-soul-v4.html` | the target prototype; `v4-ux-review.md` |
| Soap and Soul v4 Brewing | `soap-and-soul-v4-brewing.html` | `v4-brewing-art.md` |
| Soap and Soul v4 Ingredients Screen | `soap-and-soul-v4-ingredients.html` | «Комора»; `ingredients-screen.md` |
| Soap and Soul v4 Picker | — | `v4-picker.md` |
| Soap and Soul v4 Ingredients | — | landscape recipe tiles; `v4-recipe-landscape.md` |
| Soap and Soul Packs | — | «Фасовки інгредієнта»; `packs.md` |
| Soap and Soul Vocabulary | — | a view of `vocabulary.md`; the file wins |
| (none; older) | `soap-and-soul-mobile-v2.html` | v2, history only |

Shared files beside the exports: `support.js` (`project/support.js`) and `_ds/` (`project/_ds/`), which the exports
load; they also load React and Babel from unpkg.

A new page on the canvas gets a row here when a change first uses it.
