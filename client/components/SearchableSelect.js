import { h, useEffect, useRef, useState } from '../react.js'

// The opener can be a button (languages) or an editable field (programs).
// The popup is mounted only while open. Its query and cursor are per opening.
export function useSelectPopup(disabled, menuHeight = 340) {
  const trigger = useRef(null)
  const [placement, setPlacement] = useState(null)
  const open = !disabled && placement !== null
  useEffect(() => { if (disabled) setPlacement(null) }, [disabled])
  const show = () => {
    if (disabled || !trigger.current) return
    const rect = trigger.current.getBoundingClientRect()
    const below = window.innerHeight - rect.bottom
    setPlacement(below < menuHeight && rect.top > below ? 'above' : 'below')
  }
  const close = () => setPlacement(null)
  const dismiss = () => { close(); trigger.current?.focus() }
  const handlers = {
    onBlur: event => { if (!event.currentTarget.contains(event.relatedTarget)) close() },
    onKeyDown: event => {
      if (!open || event.key !== 'Escape' || event.nativeEvent?.isComposing) return
      event.preventDefault()
      event.stopPropagation()
      dismiss()
    },
  }
  return { trigger, open, above: placement === 'above', show, close, dismiss, handlers }
}

export function SearchableSelect({
  id, above, label, labelledBy, options, empty, onSelect, renderOption,
  initialIndex = 0, filter = filterOptions, busy, renderSearch,
}) {
  const [query, setQuery] = useState('')
  const [index, setIndex] = useState(Math.max(0, initialIndex))
  const search = useRef(null)
  const active = useRef(null)
  const matches = filter(options, query.trim().toLowerCase())
  const cursor = Math.min(index, matches.length - 1)
  const choiceId = i => id + '-' + i
  useEffect(() => {
    active.current?.scrollIntoView({ block: 'nearest' })
  }, [cursor, query, busy])

  const handleKey = event => {
    if (event.nativeEvent?.isComposing) return
    if (event.key === 'Enter') {
      if (matches[cursor]) onSelect(matches[cursor])
    } else if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      const step = event.key === 'ArrowDown' ? 1 : -1
      if (matches.length) setIndex((cursor + step + matches.length) % matches.length)
    } else return
    event.preventDefault()
    event.stopPropagation()
  }

  const input = h('input', {
    ref: search, autoFocus: true, autoComplete: 'off', className: 'dsh-screenkit-input', role: 'combobox',
    'aria-label': label, placeholder: label, spellCheck: renderSearch ? false : undefined,
    'aria-expanded': true, 'aria-controls': id, 'aria-autocomplete': 'list',
    'aria-activedescendant': cursor >= 0 ? choiceId(cursor) : undefined,
    value: query, onKeyDown: handleKey,
    onChange: event => { setQuery(event.target.value); setIndex(0) },
  })
  return h('div', { className: 'dsh-screenkit-languageMenu' + (above ? ' is-above' : '') },
    renderSearch ? renderSearch(input, () => { search.current?.focus(); setIndex(0) }) : input,
    h('div', { role: 'listbox', id, 'aria-labelledby': labelledBy,
      'aria-label': labelledBy ? undefined : label, 'aria-busy': busy,
      onMouseDown: event => event.preventDefault() },
      matches.map((option, i) => h('div', {
        key: option.value, id: choiceId(i), role: 'option',
        ref: cursor === i ? active : undefined, 'aria-selected': option.selected,
        className: cursor === i ? 'is-active' : '', onClick: () => onSelect(option),
      }, ...renderOption(option)))),
    !matches.length && h('div', { role: 'status', className: 'dsh-screenkit-hint' }, empty))
}

export function filterOptions(options, term) {
  return options.filter(option => option.search.includes(term))
}
