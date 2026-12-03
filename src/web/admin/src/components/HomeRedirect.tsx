import { Navigate } from 'react-router'
import { Roles } from '../auth/roles'
import { useCurrentUser } from '../auth/useCurrentUser'

/** Each role lands on its main page (Workflow.md §12.2): Admins on Products, Warehouse staff on the stock overview. */
export function HomeRedirect() {
  const currentUser = useCurrentUser()
  return <Navigate to={currentUser.data?.role === Roles.admin ? '/products' : '/stock'} replace />
}
