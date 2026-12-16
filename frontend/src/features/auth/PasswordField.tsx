import clsx from 'clsx'
import { forwardRef, useState, type InputHTMLAttributes } from 'react'
import { Input } from '../../components/ui'
import { passwordRules, passwordStrength } from '../../lib/passwordPolicy'

const Eye = ({ off }: { off?: boolean }) => (
  <svg viewBox="0 0 24 24" className="size-4" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
    <path d="M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12Z" />
    <circle cx="12" cy="12" r="3" />
    {off && <path d="M3 3l18 18" />}
  </svg>
)

/** Password input with a show/hide toggle and a Caps Lock warning (both announced to screen readers). */
export const PasswordInput = forwardRef<HTMLInputElement, InputHTMLAttributes<HTMLInputElement> & { invalid?: boolean }>(function PasswordInput(
  { className, onKeyUp, ...props },
  ref,
) {
  const [visible, setVisible] = useState(false)
  const [capsLock, setCapsLock] = useState(false)
  return (
    <>
      <div className="relative">
        <Input
          ref={ref}
          type={visible ? 'text' : 'password'}
          className={clsx('pr-10', className)}
          onKeyUp={(e) => {
            setCapsLock(e.getModifierState?.('CapsLock') ?? false)
            onKeyUp?.(e)
          }}
          {...props}
        />
        <button
          type="button"
          onClick={() => setVisible((v) => !v)}
          className="absolute inset-y-0 right-0 flex w-10 items-center justify-center rounded-r-md text-slate-400 hover:text-slate-700 dark:hover:text-slate-200"
          aria-label={visible ? 'Ocultar' : 'Mostrar'}
          aria-pressed={visible}
          title={visible ? 'Ocultar senha' : 'Mostrar senha'}
        >
          <Eye off={visible} />
        </button>
      </div>
      {capsLock && (
        <p className="text-xs font-medium text-amber-600" role="status">
          Caps Lock está ativado.
        </p>
      )}
    </>
  )
})

const strengthLabel = ['', 'Fraca', 'Razoável', 'Forte', 'Muito forte'] as const
const strengthColor = ['', 'bg-red-500', 'bg-amber-500', 'bg-emerald-500', 'bg-emerald-600'] as const

/** Live strength meter + checklist of BR-AUTH-003 rules. */
export function PasswordRequirements({ value }: { value: string }) {
  const strength = passwordStrength(value)
  return (
    <div className="space-y-2" aria-live="polite">
      <div className="flex items-center gap-2">
        <div className="flex flex-1 gap-1" aria-hidden="true">
          {[1, 2, 3, 4].map((i) => (
            <span key={i} className={clsx('h-1.5 flex-1 rounded-full transition-colors', i <= strength ? strengthColor[strength] : 'bg-slate-200 dark:bg-slate-700')} />
          ))}
        </div>
        <span className="w-20 text-right text-xs font-medium text-slate-500" data-testid="password-strength">
          {strengthLabel[strength]}
        </span>
      </div>
      <ul className="grid gap-1 text-xs sm:grid-cols-2" aria-label="Requisitos da senha">
        {passwordRules.map((r) => {
          const met = r.met(value)
          return (
            <li key={r.code} className={clsx('flex items-center gap-1.5', met ? 'text-emerald-600 dark:text-emerald-400' : 'text-slate-500')}>
              <span className={clsx('inline-flex size-4 items-center justify-center rounded-full text-[10px]', met ? 'bg-emerald-100 dark:bg-emerald-950' : 'bg-slate-100 dark:bg-slate-800')} aria-hidden="true">
                {met ? '✓' : '•'}
              </span>
              {r.label}
              <span className="sr-only">{met ? ' (atendido)' : ' (pendente)'}</span>
            </li>
          )
        })}
      </ul>
    </div>
  )
}
