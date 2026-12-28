<template>
  <section class="surface rounded-lg pb-1.5 pt-3" aria-hidden="true">
    <USkeleton class="mx-4 mb-3 h-3 w-32" />
    <ul class="flex flex-col">
      <li
        v-for="i in 3"
        :key="i"
        class="grid grid-cols-[auto_1fr_auto_auto] items-center gap-3 px-4 py-2"
      >
        <USkeleton class="size-5 rounded" />
        <USkeleton class="h-4 w-14" />
        <USkeleton class="h-3 w-16" />
        <USkeleton class="h-4 w-10" />
      </li>
    </ul>
  </section>
</template>
