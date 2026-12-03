import { Outlet } from 'react-router'
import { Roles } from '../auth/roles'
import { useCurrentUser } from '../auth/useCurrentUser'

/**
 * The gate in front of Admin-only pages, inside RequireStaff (so the user is already known and is staff).
 * Warehouse staff who open such a page by its address see a message instead of a broken page; this only chooses
 * what to show: the API checks the role on every request (Policies.Admin).
 */
export function RequireAdmin() {
  const currentUser = useCurrentUser()
  if (currentUser.data?.role === Roles.admin) return <Outlet />

  return (
    <div>
      <title>Gearnix Admin — Không có quyền</title>
      <h1 className="text-2xl font-bold">Bạn không có quyền xem trang này</h1>
      <p className="mt-2 text-muted">Trang này chỉ dành cho quản trị viên.</p>
    </div>
  )
}
