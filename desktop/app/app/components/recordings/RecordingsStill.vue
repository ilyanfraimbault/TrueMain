<script setup lang="ts">
/** A recording's picture: its thumbnail, else its champion's splash dimmed — the shell may not have made one yet. */
const props = defineProps<{ thumbnailPath: string | null, championId: number | null }>()

const { fileSrc } = useRecordings()
const { aliasOf } = useChampionStatics()

const failed = ref(false)
const thumbnail = computed(() => (failed.value ? null : fileSrc(props.thumbnailPath)))
watch(() => props.thumbnailPath, () => (failed.value = false))

const splash = computed(() => {
  const alias = props.championId ? aliasOf(props.championId) : null
  return alias ? splashOfAlias(alias) : null
})
</script>

<template>
  <img
    v-if="thumbnail"
    :src="thumbnail"
    alt=""
    class="img-skeleton size-full object-cover"
    loading="lazy"
    @error="failed = true"
  >
  <img v-else-if="splash" :src="splash" alt="" class="img-skeleton size-full object-cover object-[70%_20%] opacity-35" loading="lazy">
  <span v-else class="flex size-full items-center justify-center"><UIcon name="i-lucide-film" class="size-1/3 max-h-7 text-ink-700" /></span>
</template>
