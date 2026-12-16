// BR-AUTH-003 — mirror of backend/src/Syncora.Domain/PasswordPolicy.cs. The server is the authority; this gives live feedback.
export const PASSWORD = { minLength: 10, maxLength: 128, minDigits: 2, minUppercase: 1, minLowercase: 1, minSpecial: 1 } as const

export interface PasswordRule {
  code: string
  label: string
  met: (p: string) => boolean
}

const tally = (p: string, re: RegExp) => [...p].filter((c) => re.test(c)).length
export const isSpecial = (c: string) => !/[\p{L}\p{N}\s]/u.test(c)

export const passwordRules: PasswordRule[] = [
  { code: 'PasswordTooShort', label: `Pelo menos ${PASSWORD.minLength} caracteres`, met: (p) => p.length >= PASSWORD.minLength },
  { code: 'PasswordRequiresUpper', label: 'Uma letra maiúscula', met: (p) => tally(p, /\p{Lu}/u) >= PASSWORD.minUppercase },
  { code: 'PasswordRequiresLower', label: 'Uma letra minúscula', met: (p) => tally(p, /\p{Ll}/u) >= PASSWORD.minLowercase },
  { code: 'PasswordRequiresDigit', label: `Pelo menos ${PASSWORD.minDigits} números`, met: (p) => tally(p, /[0-9]/) >= PASSWORD.minDigits },
  { code: 'PasswordRequiresSpecial', label: 'Um caractere especial (!@#$)', met: (p) => [...p].filter(isSpecial).length >= PASSWORD.minSpecial },
]

/** Codes of the rules the password breaks (same order and codes as the server). */
export function passwordViolations(p: string): string[] {
  const v = passwordRules.filter((r) => !r.met(p)).map((r) => r.code)
  if (p.length > PASSWORD.maxLength) v.splice(1, 0, 'PasswordTooLong')
  return v
}

/** 0–4 for the strength meter: rules met, with a bonus for length beyond the minimum. */
export function passwordStrength(p: string): 0 | 1 | 2 | 3 | 4 {
  if (!p) return 0
  const met = passwordRules.filter((r) => r.met(p)).length
  if (met < passwordRules.length) return met <= 2 ? 1 : 2
  return p.length >= PASSWORD.minLength + 4 ? 4 : 3
}
