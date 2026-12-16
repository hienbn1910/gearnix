import { Fragment } from 'react'
import { Navigate, Outlet, useLocation } from 'react-router'
import { ErrorMessage } from '../components/ErrorMessage'
import { withReturnTo } from '../lib/returnTo'
import { isCustomer, useCurrentUser } from './useCurrentUser'

/**
 * Wraps the pages that need a customer: a visitor goes to sign-in and comes back afterwards. This only guides people
 * to the right page; the API checks every request itself.
 */
export function RequireCustomer() {
  const location = useLocation()
  const currentUser = useCurrentUser()

  if (currentUser.isPending) {
    return (
      <p role="status" className="text-muted">
        Đang tải…
      </p>
    )
  }

  if (currentUser.data === undefined) {
    return <ErrorMessage error={currentUser.error} onRetry={() => void currentUser.refetch()} />
  }

  if (currentUser.data === null) {
    return <Navigate to={withReturnTo('/login', `${location.pathname}${location.search}`)} replace />
  }

  if (!isCustomer(currentUser.data)) {
    return (
      <div>
        <title>Gearnix — Dành cho khách hàng</title>
        <h1 className="text-2xl font-bold">Trang dành cho khách hàng</h1>
        <p className="mt-2 text-muted">
          Chỉ tài khoản khách hàng mới mua hàng được. Hãy đăng xuất rồi đăng nhập bằng tài khoản khách hàng.
        </p>
      </div>
    )
  }

  // The key starts the page afresh when another customer signs in from another tab, so nothing the first one saw or
  // typed stays on screen.
  return (
    <Fragment key={currentUser.data.id}>
      <Outlet />
    </Fragment>
  )
}
