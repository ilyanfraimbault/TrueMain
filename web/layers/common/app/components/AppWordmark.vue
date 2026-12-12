<template>
  <span class="inline-flex items-center gap-1.5 font-bold tracking-tight">
    <AppMark class="h-[1.15em] w-[1.15em]" />
    <span class="inline-flex items-baseline">
      <!-- `forced-color-adjust: none` keeps "True" visible in Windows High Contrast, where the forced text color
           would leave the transparent fill with no gradient to show through. -->
      <span class="bg-gradient-to-r from-rosegold-400 via-rosegold-300 to-gold bg-clip-text text-transparent [forced-color-adjust:none]">True</span><span class="text-default">Main</span>
    </span>
  </span>
</template>
