import { h } from '../react.js'

export function Svg({ size = 16, children, viewBox = '0 0 16 16', ...rest }) {
  return h('svg', {
    width: size,
    height: size,
    viewBox,
    fill: 'none',
    'aria-hidden': true,
    focusable: false,
    ...rest,
  }, children)
}

export function SparkleMark() {
  return h('svg', {
    width: 29, height: 29, viewBox: '0 0 36 36', fill: 'none', 'aria-hidden': true, focusable: false,
  },
  h('defs', null,
    h('linearGradient', { id: 'dsh-screenkit-hero-frame', x1: 5, y1: 10, x2: 27, y2: 29, gradientUnits: 'userSpaceOnUse' },
      h('stop', { stopColor: '#86B7FF' }), h('stop', { offset: 1, stopColor: '#5576FF' })),
    h('linearGradient', { id: 'dsh-screenkit-hero-spark', x1: 24, y1: 4, x2: 32, y2: 13, gradientUnits: 'userSpaceOnUse' },
      h('stop', { stopColor: '#F6E8FF' }), h('stop', { offset: 0.55, stopColor: '#C4B5FD' }), h('stop', { offset: 1, stopColor: '#7C8CFF' })),
  ),
  h('rect', { x: 4.75, y: 10.75, width: 22.5, height: 18.5, rx: 5.25, fill: 'url(#dsh-screenkit-hero-frame)', fillOpacity: 0.14, stroke: 'url(#dsh-screenkit-hero-frame)', strokeWidth: 2 }),
  h('path', { d: 'M10.25 15.75H21.25M10.25 19.75H18.25M10.25 23.75H15.25', stroke: '#9CC5FF', strokeWidth: 2.25, strokeLinecap: 'round' }),
  h('path', { d: 'M27.7 3.8C28.2 6.8 29.2 7.8 32.2 8.3C29.2 8.8 28.2 9.8 27.7 12.8C27.2 9.8 26.2 8.8 23.2 8.3C26.2 7.8 27.2 6.8 27.7 3.8Z', fill: 'url(#dsh-screenkit-hero-spark)' }),
  h('path', { d: 'M31.65 13.9C31.87 15.1 32.27 15.5 33.47 15.72C32.27 15.94 31.87 16.34 31.65 17.54C31.43 16.34 31.03 15.94 29.83 15.72C31.03 15.5 31.43 15.1 31.65 13.9Z', fill: '#B6A7FF' }))
}

export function ChevronDown() {
  return h(Svg, { size: 12, viewBox: '0 0 12 12' },
    h('path', { d: 'M2.5 4.25L6 7.75L9.5 4.25', stroke: 'currentColor', strokeWidth: 1.5, strokeLinecap: 'round', strokeLinejoin: 'round' }))
}

export function ChevronRight() {
  return h(Svg, { size: 13, viewBox: '0 0 14 14' },
    h('path', { d: 'M5 3L9 7L5 11', stroke: 'currentColor', strokeWidth: 1.5, strokeLinecap: 'round', strokeLinejoin: 'round' }))
}

export function AlertIcon() {
  return h(Svg, { size: 15, viewBox: '0 0 16 16' },
    h('circle', { cx: 8, cy: 8, r: 6.25, stroke: 'currentColor', strokeWidth: 1.3 }),
    h('path', { d: 'M8 4.9V8.4', stroke: 'currentColor', strokeWidth: 1.4, strokeLinecap: 'round' }),
    h('circle', { cx: 8, cy: 10.8, r: 0.8, fill: 'currentColor' }))
}
