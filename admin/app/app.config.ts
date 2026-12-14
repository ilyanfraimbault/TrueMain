export default defineAppConfig({
  ui: {
    // The site's palettes, from `web/layers/common`'s `theme.css` (imported by
    // assets/css/main.css). `rosegold` is the brand accent, `ink` the
    // near-neutral surface base.
    colors: {
      primary: 'rosegold',
      neutral: 'ink',
    },
    // Card padding matches `web/`'s: the portal packs far more panels
    // per screen than the public site, and Nuxt UI's stock `p-4 sm:p-6` spent a
    // sixth of a card on its own margins. Same slots, same values, so the two
    // apps stay one design system.
    card: {
      slots: {
        header: 'p-3 sm:px-4 sm:py-3.5',
        body: 'p-3 sm:p-4',
        footer: 'p-3 sm:px-4',
      },
    },
    // The site's badge default (`web/layers/common/app/app.config.ts`): a
    // translucent tint and inset ring rather than a solid swatch.
    badge: {
      defaultVariants: {
        variant: 'subtle',
      },
    },
    // Every "there is nothing here" state, from the site's `empty` theme: the
    // same padded `sm` / `xs` sizes and muted description. The site defaults to
    // `soft` on its `surface` material because its empty states stand alone on
    // the page; the portal's always sit inside a card or a table already, so
    // the default here is `naked`: the text and its spacing, no second box.
    empty: {
      slots: {
        root: 'rounded-lg',
        description: 'text-muted',
      },
      variants: {
        size: {
          sm: { root: 'p-3 sm:p-4 lg:p-5' },
          xs: { root: 'gap-2 p-2 sm:p-3 lg:p-3' },
        },
      },
      defaultVariants: {
        variant: 'naked',
        size: 'sm',
      },
    },
    // The site's table header: `stat-label` micro-labels (spelled out as
    // utilities, since a `@utility` loses the cascade to the stock `th`
    // classes) and its quieter row divider, at 11px rather than 10px (#2758:
    // no label under 11px). The site's cell padding and 48px rows are left
    // out: the portal's tables are denser, and header and cells keep one
    // padding so the columns line up.
    table: {
      slots: {
        tbody: 'divide-default/60',
        th: 'text-[11px] leading-[1.2] font-medium uppercase tracking-[0.12em] text-dimmed',
        separator: 'bg-(--ui-border)',
      },
    },
    // Nuxt UI paints a skeleton `bg-elevated`, the same fill most cards in the
    // portal use. `ink-700` reads as contrast at the `animate-pulse` half-opacity
    // a skeleton actually sits at, where the next ladder step (`bg-accented`)
    // blends back to invisible.
    // See web/layers/common/app/app.config.ts for the full reasoning.
    skeleton: {
      base: 'bg-ink-700',
    },
  },
})
