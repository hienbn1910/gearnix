import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useEffect } from 'react'
import { Navigate, Outlet, useLocation, useNavigate } from 'react-router'
import { clearSession, signOutRequest } from '../auth/authMutations'
import { Roles } from '../auth/roles'
import { useCurrentUser } from '../auth/useCurrentUser'
import { withReturnTo } from '../lib/returnTo'
import { AdminLayout } from './AdminLayout'
import { ErrorMessage } from './ErrorMessage'

/**
 * The gate in front of every admin page. Which screen a role sees is only a convenience:
 * the API checks the role on every request (Policies.Admin).
 */
export function RequireStaff() {
  const location = useLocation()
  const currentUser = useCurrentUser()

  if (currentUser.isPending) {
    return (
      <p role="status" className="p-6 text-muted">
        Đang kiểm tra đăng nhập…
      </p>
    )
  }

  if (currentUser.isError) {
    return (
      <div className="mx-auto max-w-5xl p-6">
        <ErrorMessage error={currentUser.error} onRetry={() => void currentUser.refetch()} />
      </div>
    )
  }

  const user = currentUser.data
  if (user === null) return <Navigate to={withReturnTo('/login', `${location.pathname}${location.search}`)} replace />
  if (user.role === Roles.customer) return <SignOutCustomer />

  return (
    <AdminLayout user={user}>
      {user.role === Roles.admin ? (
        <Outlet />
      ) : (
        <div>
          <title>Gearnix Admin</title>
          <h1 className="text-2xl font-bold">Xin chào, {user.fullName}</h1>
          <p className="mt-2 text-muted">
            Các trang dành cho nhân viên kho (nhập kho, tồn kho, đơn hàng) sẽ có ở các tuần sau.
          </p>
        </div>
      )}
    </AdminLayout>
  )
}

/**
 * A customer is signed out at once and sent to the sign-in page with an explanation.
 * Only a successful sign-out leaves this screen; otherwise the customer would be sent back here again and again.
 */
function SignOutCustomer() {
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const { mutate: signOut, isError, error } = useMutation({
    mutationFn: signOutRequest,
    onSuccess: () => {
      // One navigation, from here: the sign-in page with the reason. It happens in the same render as
      // clearing the session, so the page guard never redirects on its own.
      void navigate('/login', { replace: true, state: { staffOnly: true } })
      clearSession(queryClient)
    },
  })

  useEffect(() => signOut(), [signOut])

  if (isError) {
    return (
      <div className="mx-auto max-w-5xl p-6">
        <p className="mb-3">Ứng dụng này chỉ dành cho nhân viên, nhưng chưa đăng xuất được.</p>
        <ErrorMessage error={error} onRetry={() => signOut()} />
      </div>
    )
  }

  return (
    <p role="status" className="p-6 text-muted">
      Ứng dụng này chỉ dành cho nhân viên. Đang đăng xuất…
    </p>
  )
}
