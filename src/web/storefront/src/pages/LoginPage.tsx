import { type FormEvent, useState } from 'react'
import { Link, Navigate, useSearchParams } from 'react-router'
import { z } from 'zod'
import { ApiError } from '../api/client'
import { useSignIn } from '../auth/authMutations'
import { useCurrentUser } from '../auth/useCurrentUser'
import { FormField } from '../components/FormField'
import { type FieldErrors, apiFieldErrors, focusFirstError, zodFieldErrors } from '../lib/forms'
import { errorMessage } from '../lib/messages'
import { safeReturnTo } from '../lib/returnTo'

const loginSchema = z.object({
  email: z.string().trim().min(1, 'Vui lòng nhập email.'),
  password: z.string().min(1, 'Vui lòng nhập mật khẩu.'),
})

export function LoginPage() {
  const [searchParams] = useSearchParams()
  const returnTo = safeReturnTo(searchParams.get('returnTo'))
  const currentUser = useCurrentUser()
  const signIn = useSignIn()

  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [errors, setErrors] = useState<FieldErrors>({})
  const [formError, setFormError] = useState<string>()

  // Also how a successful sign-in leaves this page: the mutation stores the user, and this re-render redirects.
  if (currentUser.data) return <Navigate to={returnTo} replace />

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const result = loginSchema.safeParse({ email, password })
    if (!result.success) {
      const fieldErrors = zodFieldErrors(result.error)
      setErrors(fieldErrors)
      focusFirstError(fieldErrors)
      return
    }
    setErrors({})
    setFormError(undefined)
    signIn.mutate(result.data, {
      onError: (error) => {
        // invalid_credentials covers unknown email, wrong password and a locked account alike.
        if (error instanceof ApiError && error.code === 'validation_failed') {
          const fieldErrors = apiFieldErrors(error)
          setErrors(fieldErrors)
          focusFirstError(fieldErrors)
        }
        setFormError(errorMessage(error))
      },
    })
  }

  return (
    <div className="mx-auto max-w-sm">
      <title>Gearnix — Đăng nhập</title>
      <h1 className="text-2xl font-bold">Đăng nhập</h1>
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
          id="password"
          label="Mật khẩu"
          type="password"
          autoComplete="current-password"
          value={password}
          onChange={(e) => setPassword(e.target.value)}
          error={errors.password}
        />
        <button
          type="submit"
          disabled={signIn.isPending}
          className="w-full rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover disabled:bg-muted"
        >
          {signIn.isPending ? 'Đang đăng nhập…' : 'Đăng nhập'}
        </button>
      </form>
      <p className="mt-4 text-sm">
        Chưa có tài khoản?{' '}
        <Link to={{ pathname: '/register', search: searchParams.toString() }} className="text-primary underline hover:text-primary-hover">
          Đăng ký
        </Link>
      </p>
    </div>
  )
}
