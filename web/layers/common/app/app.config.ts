export default defineAppConfig({
  ui: {
    colors: {
      // Custom palettes defined in assets/css/theme.css @theme. `rosegold` is
      // the brand accent — brand, interaction and drawn measurements
      // (`--color-data-good` is `rosegold-400`), but never a figure nor a
      // generic surface tint; `ink` is the near-neutral, faintly cool
      // charcoal every surface is built from. The two are deliberately
      // unrelated in hue — that separation is what lets a scarce warm accent
      // register at all.
      primary: 'rosegold',
      neutral: 'ink',
    },
    // `text-2xs` is the theme's own font-size step (theme.css). Declared to
    // tailwind-merge so it conflicts with the stock `text-sm`/`text-xs` of a
    // slot (and wins when it comes last) instead of being kept beside it.
    tv: {
      twMergeConfig: {
        extend: { theme: { text: ['2xs'] } },
      },
    },
    // Give every UCard the app-wide `surface` material (the dashboard tile's
    // translucent pane — see theme.css) and trim the default padding a notch.
    //
    // Nuxt UI *appends* per-variant `root` classes rather than replacing them,
    // and a plain utility out-cascades a `@utility` declaration. That is why
    // `soft`'s stock `bg-elevated/50` has to be overridden here: left alone it
    // wins over `surface`'s background-color and every card turns grey. The
    // override restates the fill `surface` was going to paint.
    card: {
      slots: {
        root: 'surface rounded-2xl',
        header: 'p-3 sm:px-4 sm:py-3.5',
        body: 'p-3 sm:p-4',
        footer: 'p-3 sm:px-4',
      },
      variants: {
        variant: {
          soft: {
            root: 'bg-(--ui-bg-surface) divide-y divide-default',
          },
        },
      },
      defaultVariants: {
        variant: 'soft',
      },
    },
    // Filled buttons carry the same keycap edge as the cards they sit on, so a
    // control reads as a key rather than a flat swatch. Only the variants that
    // paint a fill: on `ghost` / `link` / `outline` there is no surface for a
    // lit top edge to belong to, and it would float as a stray hairline.
    button: {
      variants: {
        variant: {
          solid: 'keycap',
          soft: 'keycap',
          subtle: 'keycap',
        },
      },
      compoundVariants: [
        { color: 'primary', variant: 'solid', class: 'bg-linear-to-b from-rosegold-300 to-rosegold-500 hover:brightness-110 disabled:brightness-100 aria-disabled:brightness-100' },
      ],
    },
    // Every "there is nothing here" state on the site. Themed rather
    // than styled per call site for the same reason `card` is: one padding
    // and one title style for every empty state.
    //
    // `soft` is the default and carries the app-wide `surface` material — and,
    // exactly like `card` above, its stock `bg-elevated/50` has to be restated
    // here or the plain utility out-cascades `surface`'s background. Only `soft` is overridden: the one
    // place that wants a *placeholder* rather than a surface — the matchup
    // draft stage — asks for `naked` and paints its own dashed, recessed frame
    // at the call site. `description` drops Nuxt UI's `text-toned` for the
    // site's own muted/highlighted split.
    empty: {
      slots: {
        root: 'rounded-lg',
      },
      variants: {
        variant: {
          soft: {
            root: 'surface bg-(--ui-bg-surface)',
            description: 'text-muted',
          },
        },
        // Nuxt UI's `size` scales the type and the avatar but not the box, so a
        // "small" empty state still sat in the full `p-4 sm:p-6 lg:p-8` block.
        // These two carry the padding that makes one usable inside a card body
        // or a compact list, which is where most of them live — without
        // it, converting a `py-3` line grew it threefold.
        size: {
          sm: { root: 'p-3 sm:p-4 lg:p-5' },
          xs: { root: 'gap-2 p-2 sm:p-3 lg:p-3' },
        },
      },
      defaultVariants: {
        variant: 'soft',
      },
    },
    // Nuxt UI paints a skeleton `bg-elevated` — the exact fill of every
    // `surface` card. A skeleton inside a card would therefore be invisible:
    // same colour, no edge, nothing to see while a page loads.
    //
    // `ink-700` rather than the next ladder step (`bg-accented`, #24242a)
    // because `animate-pulse` is `50% { opacity: .5 }` — half of every cycle the
    // fill is blended halfway back into whatever is behind it. Accented at 50%
    // over a card lands on #1f1f25 and disappears again; ink-700 at 50% lands
    // near #2a2a31, which is the contrast the static swatch only *looks* like it
    // has. Judge a skeleton colour at half opacity, not at full.
    skeleton: {
      base: 'bg-ink-700',
    },
    // `subtle` ships a translucent `bg-{color}/10` fill + a matching
    // `ring ring-inset ring-{color}/25`, which is the right shape for a badge:
    // it tints without becoming a surface of its own, and keeps the per-color
    // (pick vs. win) distinction those variants carry.
    //
    // The two small sizes ship 8px and 10px labels, under the 11px floor of
    // functional text: both take `text-2xs`.
    badge: {
      defaultVariants: {
        variant: 'subtle',
      },
      variants: {
        size: {
          xs: { base: 'text-2xs/3' },
          sm: { base: 'text-2xs/3' },
        },
      },
    },
    // The list tables (`/truemains`, `/champions`). The table is a
    // `surface` card; header cells are the site's `stat-label` labels and
    // rows sit at 48px. Cells tighten under `@xl` (the table is a container):
    // on a phone every pixel the padding keeps goes to the name column.
    //
    // The header label is spelled out as plain utilities instead of applying
    // `stat-label`: a `@utility` loses the cascade to the stock `th` classes
    // (`text-sm font-semibold text-highlighted`), while tailwind-merge drops
    // those in favour of these. The clickable-row hover lives with the row
    // click in `utils/table-rows.ts` (`CLICKABLE_ROW_CLASS`): the tables
    // do not pass `@select`, so the stock `data-selectable` rules never apply.
    table: {
      slots: {
        root: 'surface rounded-xl',
        tbody: 'divide-default/60',
        th: 'px-1.5 py-2.5 first:ps-3 last:pe-3 @xl:px-2 text-2xs leading-[1.2] font-medium @xl:text-xs text-dimmed',
        td: 'h-12 px-1.5 py-0 first:ps-3 last:pe-3 @xl:px-2 text-sm text-default',
        separator: 'bg-(--ui-border)',
      },
    },
    // Long-form text — `/about`, `/privacy`, `/terms`. Nuxt UI's prose
    // defaults are tuned for documentation pages (a `text-2xl` bold h2, 20px
    // paragraph gaps); this app's prose sits inside a `surface` card and reads
    // as long-form copy: a 16px `text-base` body on a 28px line,
    // `text-muted`, held to a measure of about 68 characters so the line, not
    // the card, sets the width — `33em`, not `68ch`: Inter's `0`, which `ch`
    // measures, is wider than its average letter, and 68ch prints ~84 a line;
    // `text-xl` / `text-lg` semibold `text-highlighted` headings, one
    // clear step above the body — the muted/highlighted split from DESIGN.md.
    //
    // Spacing is a 16px rhythm (`my-4`, collapsing between siblings) with the
    // outer margins trimmed by `first:` / `last:`, so a block placed first or
    // last in a padded card adds nothing to the padding. A page grouping its
    // text into `<section>`s spaces those itself (`space-y-8`); an h2 that is
    // not first in its parent brings the same 32px on its own.
    //
    // `text-wrap` restores normal wrapping over the default `text-pretty`, and
    // links keep the body weight (the default is `font-medium`), so long-form
    // text reads like the rest of the site. `strong` is the
    // site's emphasis — one weight step and the default text colour, not bold.
    prose: {
      h2: {
        slots: {
          base: 'text-xl font-semibold mt-8 mb-4 first:mt-0',
        },
      },
      h3: {
        slots: {
          base: 'text-lg font-semibold mt-8 mb-3 first:mt-0',
        },
      },
      p: {
        base: 'my-4 first:mt-0 last:mb-0 max-w-[33em] text-base leading-7 text-muted text-wrap',
      },
      ul: {
        base: 'my-4 first:mt-0 last:mb-0 max-w-[33em] ps-5 text-base text-muted marker:text-muted',
      },
      li: {
        base: 'my-1.5 ps-0 leading-7',
      },
      a: {
        base: 'font-normal',
      },
      strong: {
        base: 'font-medium text-default',
      },
    },
  },
})
