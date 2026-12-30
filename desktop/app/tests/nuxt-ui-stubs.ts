/** Nuxt UI's components as the plain elements a test clicks and reads. */
export const uiStubs = {
  UIcon: { props: ['name'], template: '<i :data-icon="name" />' },
  UKbd: true,
  UButton: {
    props: ['label', 'icon', 'loading', 'disabled'],
    template: '<button type="button" :disabled="disabled || loading">{{ label }}<slot /></button>',
  },
  UInput: {
    props: ['modelValue'],
    emits: ['update:modelValue'],
    template: '<input :value="modelValue" @input="$emit(\'update:modelValue\', $event.target.value)">',
  },
  UDropdownMenu: {
    props: ['items'],
    template: '<div class="menu"><slot /><button v-for="item in (items ?? []).flat()" :key="item.label" class="item" @click="item.onSelect?.()">{{ item.label }}</button></div>',
  },
  USelect: true,
  USelectMenu: true,
  UPopover: true,
  USkeleton: true,
  UAlert: { props: ['title', 'description'], template: '<div role="alert">{{ title }} {{ description }}</div>' },
  UTabs: {
    props: ['modelValue', 'items'],
    emits: ['update:modelValue'],
    template: '<div><button v-for="item in items" :key="item.value" class="tab" @click="$emit(\'update:modelValue\', item.value)">{{ item.label }}</button></div>',
  },
  UModal: {
    props: ['open', 'title', 'content'],
    emits: ['update:open', 'after:leave'],
    template: '<div v-if="open" role="dialog"><slot name="content" /><slot name="body" /></div>',
  },
}
