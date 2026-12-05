<script setup lang="ts">
/**
 * The questions a player asks before installing a League companion (#2072),
 * answered from what the app does (`.claude/docs/features.md`, desktop) —
 * nothing here may promise more than it ships.
 */
const QUESTIONS = [
  {
    label: 'Is it free?',
    content: 'Yes, with no account to create.',
  },
  {
    label: 'Is it safe to use with Riot and Vanguard?',
    content: 'It only reads the local APIs Riot documents for third-party tools. It injects nothing, reads no game memory, and never acts unless you click.',
  },
  {
    label: 'Which computers does it run on?',
    content: 'macOS 13.3 or later, and Windows 10 or 11 (64-bit), with the League client on the same computer.',
  },
  {
    label: 'Does the overlay work in full screen?',
    content: 'On macOS, yes. On Windows, play in Borderless or Windowed. Alt+Shift+O (⌥⇧O on a Mac) hides it.',
  },
  {
    label: 'Where are my recordings stored?',
    content: String.raw`Recording is off until you turn it on. Games go to Movies/TrueMain on macOS and Videos\TrueMain on Windows; clips are never deleted.`,
  },
  {
    label: 'What does the app send?',
    content: 'It asks truemain.lol for picks, builds and benchmarks, plus anonymous usage counts you can turn off in its menu. Your games and recordings stay on your computer.',
  },
  {
    label: 'How does it update?',
    content: 'By itself, in the background — never during champion select or a game.',
  },
]
</script>

<template>
  <UAccordion
    :items="QUESTIONS"
    type="multiple"
    :ui="{ item: 'border-default', trigger: 'py-4 text-base font-medium text-highlighted', body: 'pb-5 text-sm leading-relaxed text-muted text-pretty max-w-3xl' }"
  />
</template>
