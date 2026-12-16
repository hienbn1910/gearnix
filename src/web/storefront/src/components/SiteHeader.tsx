import { Link, NavLink, useLocation } from 'react-router'
import { useSignOut } from '../auth/authMutations'
import { isCustomer, useCurrentUser } from '../auth/useCurrentUser'
import { useCart } from '../cart/useCart'
import { errorMessage } from '../lib/messages'
import { withReturnTo } from '../lib/returnTo'

export function SiteHeader() {
  const location = useLocation()
  const currentUser = useCurrentUser()
  const signOut = useSignOut()

  // On the sign-in and register pages the links keep the existing return path.
  const onAuthPage = location.pathname === '/login' || location.pathname === '/register'
  const here = `${location.pathname}${location.search}`
  const authLink = (page: '/login' | '/register') => (onAuthPage ? `${page}${location.search}` : withReturnTo(page, here))

  const linkClass = 'text-primary hover:text-primary-hover hover:underline'

  return (
    <header className="border-b border-border bg-white">
      <div className="mx-auto flex max-w-5xl flex-wrap items-center justify-between gap-3 px-4 py-3">
        <Link to="/" className="text-xl font-bold text-primary">
          Gearnix
        </Link>

        {currentUser.data ? (
          <div className="flex flex-wrap items-center gap-3">
            {isCustomer(currentUser.data) && (
              <>
                <CartLink className={linkClass} />
                <NavLink to="/orders" className={linkClass}>
                  Đơn của tôi
                </NavLink>
              </>
            )}
            <span>Xin chào, {currentUser.data.fullName}</span>
            <button
              type="button"
              onClick={() => signOut.mutate()}
              disabled={signOut.isPending}
              className="rounded-md border border-border px-3 py-1 hover:border-primary hover:text-primary-hover disabled:text-muted"
            >
              Đăng xuất
            </button>
            {signOut.isError && (
              <span role="alert" className="text-sm text-danger">
                {errorMessage(signOut.error)}
              </span>
            )}
          </div>
        ) : (
          // Shown also when /api/auth/me failed: signing in is still the way forward.
          !currentUser.isPending && (
            <div className="flex gap-4">
              <Link to={authLink('/login')} className={linkClass}>
                Đăng nhập
              </Link>
              <Link to={authLink('/register')} className={linkClass}>
                Đăng ký
              </Link>
            </div>
          )
        )}
      </div>
    </header>
  )
}

/** The number is how many SKUs the cart holds, not units; it is left out until the cart is known. */
function CartLink({ className }: { className: string }) {
  const cart = useCart()
  const count = cart.data?.items.length ?? 0
  return (
    <NavLink to="/cart" className={className}>
      Giỏ hàng
      {count > 0 && (
        <>
          {' '}
          <span aria-hidden="true">({count})</span>
          <span className="sr-only">, {count} loại sản phẩm</span>
        </>
      )}
    </NavLink>
  )
}
