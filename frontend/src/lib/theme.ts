// Visual palette: column colors by workflow category and a stable gradient per project (derived from its key).
import type { ColumnCategory, Task } from './types'

export const columnTheme: Record<ColumnCategory, { bg: string; bar: string; dot: string; count: string; add: string; emoji: string }> = {
  todo: {
    bg: 'bg-sky-50/90 dark:bg-sky-950/30',
    bar: 'from-sky-400 to-blue-500',
    dot: 'bg-sky-500',
    count: 'bg-sky-100 text-sky-700 dark:bg-sky-900/60 dark:text-sky-200',
    add: 'text-sky-700 hover:bg-sky-100 dark:text-sky-300 dark:hover:bg-sky-900/40',
    emoji: '📝',
  },
  in_progress: {
    bg: 'bg-amber-50/90 dark:bg-amber-950/30',
    bar: 'from-amber-400 to-orange-500',
    dot: 'bg-amber-500',
    count: 'bg-amber-100 text-amber-800 dark:bg-amber-900/60 dark:text-amber-200',
    add: 'text-amber-800 hover:bg-amber-100 dark:text-amber-300 dark:hover:bg-amber-900/40',
    emoji: '🚀',
  },
  done: {
    bg: 'bg-emerald-50/90 dark:bg-emerald-950/30',
    bar: 'from-emerald-400 to-teal-500',
    dot: 'bg-emerald-500',
    count: 'bg-emerald-100 text-emerald-700 dark:bg-emerald-900/60 dark:text-emerald-200',
    add: 'text-emerald-700 hover:bg-emerald-100 dark:text-emerald-300 dark:hover:bg-emerald-900/40',
    emoji: '✅',
  },
}

/** Left accent stripe on cards, by priority. */
export const priorityStripe: Record<Task['priority'], string> = {
  none: 'border-l-slate-200 dark:border-l-slate-700',
  low: 'border-l-slate-400',
  medium: 'border-l-sky-500',
  high: 'border-l-amber-500',
  urgent: 'border-l-rose-500',
}

const gradients = [
  'from-violet-500 to-fuchsia-500',
  'from-sky-500 to-indigo-500',
  'from-emerald-500 to-teal-500',
  'from-amber-500 to-orange-500',
  'from-rose-500 to-pink-500',
  'from-cyan-500 to-blue-500',
  'from-indigo-500 to-purple-600',
  'from-lime-500 to-emerald-600',
]

/** Same project → same gradient everywhere (list, board header, drawer). */
export function projectGradient(key: string) {
  let h = 0
  for (const c of key) h = (h * 31 + c.charCodeAt(0)) >>> 0
  return gradients[h % gradients.length]
}
