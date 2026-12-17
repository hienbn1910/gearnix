import type { ReactNode } from 'react'
import { Link, NavLink } from 'react-router'
import { useSignOut } from '../auth/authMutations'
import { Roles } from '../auth/roles'
import type { CurrentUser } from '../auth/useCurrentUser'
import { errorMessage } from '../lib/messages'

type Props = {
  user: CurrentUser
  children: ReactNode
}

export function AdminLayout({ user, children }: Props) {
  const signOut = useSignOut()
  const navClass = ({ isActive }: { isActive: boolean }) =>
    isActive ? 'font-semibold text-primary' : 'text-ink hover:text-primary-hover hover:underline'

  return (
    <div className="min-h-screen">
      <header className="border-b border-border bg-white">
        <div className="mx-auto flex max-w-6xl flex-wrap items-center justify-between gap-3 px-4 py-3">
          <div className="flex flex-wrap items-center gap-6">
            <Link to="/" className="text-xl font-bold text-primary">
              Gearnix Admin
            </Link>
            {/* Pages by role (Workflow.md §12.2); the API still checks every request. */}
            <nav aria-label="Trang quản trị" className="flex flex-wrap gap-4">
              {user.role === Roles.admin && (
                <>
                  <NavLink to="/products" className={navClass}>
                    Sản phẩm
                  </NavLink>
                  <NavLink to="/categories" className={navClass}>
                    Danh mục
                  </NavLink>
                  <NavLink to="/warehouses" className={navClass}>
                    Kho
                  </NavLink>
                </>
              )}
              <NavLink to="/orders" className={navClass}>
                Đơn hàng
              </NavLink>
              {/* `end`: the stock sub-pages (receipt, ledger, adjustment) must not mark "Tồn kho" as current too. */}
              <NavLink to="/stock" end className={navClass}>
                Tồn kho
              </NavLink>
              <NavLink to="/stock/receipts/new" className={navClass}>
                Nhập kho
              </NavLink>
            </nav>
          </div>
          <div className="flex flex-wrap items-center gap-3">
            <span>{user.fullName}</span>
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
        </div>
      </header>
      <main className="mx-auto max-w-6xl px-4 py-6">{children}</main>
    </div>
  )
}
