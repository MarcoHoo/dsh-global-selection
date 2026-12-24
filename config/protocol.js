// The wire version changes independently of the plugin release number.
// Missing version = original full-snapshot protocol.
export const PROTOCOL = 2
export const CAPABILITIES = Object.freeze(['hotkeys', 'selection-policy', 'list-programs', 'translation-patches'])
