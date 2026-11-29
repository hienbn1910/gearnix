import { type FormEvent, useState } from 'react'
import { Link, Navigate, useSearchParams } from 'react-router'
import { z } from 'zod'
import { ApiError } from '../api/client'
import { useRegister } from '../auth/authMutations'
import { useCurrentUser } from '../auth/useCurrentUser'
import { FormField } from '../components/FormField'
import { type FieldErrors, apiFieldErrors, focusFirstError, zodFieldErrors } from '../lib/forms'
import { errorMessage } from '../lib/messages'
import { safeReturnTo } from '../lib/returnTo'

// The same limits as the API's RegisterRequestValidator.
const registerSchema = z.object({
  email: z
    .string()
    .trim()
    .min(1, 'Vui lòng nhập email.')
    .max(256, 'Email tối đa 256 ký tự.')
    .pipe(z.email('Email chưa đúng định dạng.')),
  fullName: z.string().trim().min(1, 'Vui lòng nhập họ tên.').max(100, 'Họ tên tối đa 100 ký tự.'),
  password: z.string().min(8, 'Mật khẩu cần ít nhất 8 ký tự.').max(128, 'Mật khẩu tối đa 128 ký tự.'),
})

export function RegisterPage() {
  const [searchParams] = useSearchParams()
  const returnTo = safeReturnTo(searchParams.get('returnTo'))
  const currentUser = useCurrentUser()
  const register = useRegister()

  const [email, setEmail] = useState('')
  const [fullName, setFullName] = useState('')
  const [password, setPassword] = useState('')
  const [errors, setErrors] = useState<FieldErrors>({})
  const [formError, setFormError] = useState<string>()

  // Also how a successful sign-in leaves this page: the mutation stores the user, and this re-render redirects.
  if (currentUser.data) return <Navigate to={returnTo} replace />

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const result = registerSchema.safeParse({ email, fullName, password })
    if (!result.success) {
      const fieldErrors = zodFieldErrors(result.error)
      setErrors(fieldErrors)
      focusFirstError(fieldErrors)
      return
    }
    setErrors({})
    setFormError(undefined)
    // Phone and city are optional in the API and not asked for here.
    register.mutate(
      { ...result.data, phone: null, city: null },
      {
        onError: (error) => {
          if (error instanceof ApiError && error.code === 'email_taken') {
            setErrors({ email: errorMessage(error) })
            focusFirstError({ email: errorMessage(error) })
          } else if (error instanceof ApiError && error.code === 'validation_failed') {
            const fieldErrors = apiFieldErrors(error)
            setErrors(fieldErrors)
            focusFirstError(fieldErrors)
            setFormError(errorMessage(error))
          } else {
            setFormError(errorMessage(error))
          }
        },
      },
    )
  }

  return (
    <div className="mx-auto max-w-sm">
      <title>Gearnix — Đăng ký</title>
      <h1 className="text-2xl font-bold">Đăng ký</h1>
      <form onSubmit={submit} noValidate className="mt-4 space-y-4">
        {formError && (
          <p role="alert" className="rounded-md border border-danger bg-danger-surface p-3 text-danger">
            {formError}
          </p>
        )}
        <FormField
          id="email"
          label="Email"
          type="email"
          autoComplete="email"
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          error={errors.email}
        />
        <FormField
          id="fullName"
          label="Họ tên"
          autoComplete="name"
          value={fullName}
          onChange={(e) => setFullName(e.target.value)}
          error={errors.fullName}
        />
        <FormField
          id="password"
          label="Mật khẩu (ít nhất 8 ký tự)"
          type="password"
          autoComplete="new-password"
          value={password}
          onChange={(e) => setPassword(e.target.value)}
          error={errors.password}
        />
        <button
          type="submit"
          disabled={register.isPending}
          className="w-full rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover disabled:bg-muted"
        >
          {register.isPending ? 'Đang đăng ký…' : 'Đăng ký'}
        </button>
      </form>
      <p className="mt-4 text-sm">
        Đã có tài khoản?{' '}
        <Link to={{ pathname: '/login', search: searchParams.toString() }} className="text-primary underline hover:text-primary-hover">
          Đăng nhập
        </Link>
      </p>
    </div>
  )
}
