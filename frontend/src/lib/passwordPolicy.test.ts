import { describe, expect, it } from 'vitest'
import { passwordStrength, passwordViolations } from './passwordPolicy'

// Same table as backend/tests/Syncora.Domain.Tests/PasswordPolicyTests.cs (BR-AUTH-003).
describe('password policy (mirror of the server)', () => {
  it.each(['Demo@12345', 'Correct horse 42!', 'Ção-Paulo-2026'])('accepts %s', (p) => expect(passwordViolations(p)).toEqual([]))

  it.each([
    ['Ab1!x2', 'PasswordTooShort'],
    ['demo@12345', 'PasswordRequiresUpper'],
    ['DEMO@12345', 'PasswordRequiresLower'],
    ['Demo@abcde1', 'PasswordRequiresDigit'],
    ['Demo123456', 'PasswordRequiresSpecial'],
    ['Demo 123456', 'PasswordRequiresSpecial'],
  ])('rejects %s with %s', (p, code) => expect(passwordViolations(p)).toEqual([code]))

  it('reports every violation at once', () => {
    expect(passwordViolations('')).toEqual(['PasswordTooShort', 'PasswordRequiresUpper', 'PasswordRequiresLower', 'PasswordRequiresDigit', 'PasswordRequiresSpecial'])
    expect(passwordViolations('a'.repeat(129) + 'A1!2')).toContain('PasswordTooLong')
  })

  it('grades strength', () => {
    expect(passwordStrength('')).toBe(0)
    expect(passwordStrength('abc')).toBe(1)
    expect(passwordStrength('Demo123456')).toBe(2)
    expect(passwordStrength('Demo@12345')).toBe(3)
    expect(passwordStrength('Demo@12345 longer')).toBe(4)
  })
})
