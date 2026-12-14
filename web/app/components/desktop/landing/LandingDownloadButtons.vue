<script setup lang="ts">
import type { DesktopPlatform, DesktopRelease } from '#shared/types/desktop'

/**
 * The download call to action: the visitor's installer first and the
 * other beside it once the platform is read; both side by side before that, and
 * on Linux. A phone cannot install the app, so there the one action keeps the
 * link for the computer (the share sheet, else a copy) and the installers are
 * plain links. Installers go through the stable per-platform links
 * (`/api/desktop/download/{platform}`), so the page never names a file.
 */
const props = defineProps<{
  release: DesktopRelease | null | undefined
  pending: boolean
  failed: boolean
  platform: DesktopPlatform | null
  other: DesktopPlatform | null
  onPhone: boolean
}>()

const available = (target: DesktopPlatform) => Boolean(props.release?.installers[target])
const downloadUrl = (target: DesktopPlatform) => `/api/desktop/download/${target}`

const actionToast = useActionToast()

/** Hands the page to the visitor's computer: the share sheet where there is one, else the link copied. */
async function sendToComputer() {
  const url = new URL('/download', window.location.origin).toString()
  if (typeof navigator.share === 'function') {
    try {
      await navigator.share({ title: 'TrueMain desktop app', url })
    }
    catch {
      // The visitor dismissed the sheet (`AbortError`): nothing to report.
    }
    return
  }
  if (await writeToClipboard(url)) actionToast.success('Link copied', 'Open it on your computer to download the app.')
  else actionToast.failure('Could not copy the link', 'Your browser blocked clipboard access — copy it from the address bar instead.')
}

const releasedOn = computed(() => (props.release
  ? new Date(props.release.publishedAt).toLocaleDateString('en-GB', { day: 'numeric', month: 'long', year: 'numeric', timeZone: 'UTC' })
  : null))
</script>

<template>
  <div class="flex flex-col gap-3">
    <template v-if="release && onPhone">
      <UButton
        size="xl"
        icon="i-lucide-send"
        label="Send this page to my computer"
        class="justify-center"
        @click="sendToComputer"
      />
      <p class="text-sm text-dimmed">
        The app runs on a computer, next to the League client.
        <br>Free · Version {{ release.version }} · {{ releasedOn }}
        <template v-if="release.channel === 'beta'">
          <br>Test build: it reads this preprod's data, not truemain.lol's.
        </template>
      </p>
      <p class="flex flex-wrap gap-x-4 gap-y-1 text-sm text-muted">
        <span>Installers:</span>
        <template v-for="target in (['mac', 'windows'] as const)" :key="target">
          <ULink
            v-if="available(target)"
            :to="downloadUrl(target)"
            external
            class="inline-flex items-center gap-1.5 text-default underline underline-offset-4 hover:text-highlighted"
          >
            <UIcon :name="DESKTOP_PLATFORMS[target].icon" class="size-4 shrink-0" />
            {{ DESKTOP_PLATFORMS[target].label }}
          </ULink>
        </template>
      </p>
    </template>
    <template v-else-if="release">
      <div class="flex flex-col gap-3 sm:flex-row">
        <template v-if="platform">
          <UButton
            :to="downloadUrl(platform)"
            external
            size="xl"
            :icon="DESKTOP_PLATFORMS[platform].icon"
            :label="`Download for ${DESKTOP_PLATFORMS[platform].label}`"
            :disabled="!available(platform)"
            class="justify-center"
          />
          <UButton
            v-if="other && available(other)"
            :to="downloadUrl(other)"
            external
            size="xl"
            color="neutral"
            variant="ghost"
            :icon="DESKTOP_PLATFORMS[other].icon"
            :label="DESKTOP_PLATFORMS[other].label"
            class="justify-center"
          />
        </template>
        <template v-else>
          <UButton
            v-for="target in (['mac', 'windows'] as const)"
            :key="target"
            :to="downloadUrl(target)"
            external
            size="xl"
            :color="target === 'mac' ? 'primary' : 'neutral'"
            :variant="target === 'mac' ? 'solid' : 'subtle'"
            :icon="DESKTOP_PLATFORMS[target].icon"
            :label="`Download for ${DESKTOP_PLATFORMS[target].label}`"
            :disabled="!available(target)"
            class="justify-center"
          />
        </template>
      </div>
      <p class="text-sm text-dimmed">
        Free · Version {{ release.version }} · {{ releasedOn }}
        <!-- Preprod serves the build made against preprod: a tester must know which data it reads. -->
        <template v-if="release.channel === 'beta'">
          <br>Test build: it reads this preprod's data, not truemain.lol's.
        </template>
      </p>
    </template>

    <UAlert
      v-else-if="failed"
      color="warning"
      variant="subtle"
      icon="i-lucide-cloud-off"
      title="The download is unavailable for a moment"
      description="The list of releases could not be read. Try again in a few minutes."
      class="max-w-md"
    />
    <template v-else-if="!pending">
      <UButton
        size="xl"
        color="neutral"
        variant="subtle"
        icon="i-lucide-download"
        label="Coming soon"
        disabled
        class="justify-center self-start"
      />
      <p class="text-sm text-dimmed">
        The first beta is on its way; it will be offered here.
      </p>
    </template>
  </div>
</template>
