import { useCurrentUser } from '../auth/useCurrentUser'
import { ErrorMessage } from '../components/ErrorMessage'

const roleNames: Record<string, string> = {
  Admin: 'Quản trị viên',
  WarehouseStaff: 'Nhân viên kho',
  Customer: 'Khách hàng',
}

export function HomePage() {
  const currentUser = useCurrentUser()

  return (
    <section aria-labelledby="account-heading">
      <h1 id="account-heading" className="text-2xl font-bold">
        Tài khoản
      </h1>

      {currentUser.isPending && (
        <p role="status" className="mt-4 text-muted">
          Đang kiểm tra đăng nhập…
        </p>
      )}

      {currentUser.isError && (
        <div className="mt-4">
          <ErrorMessage error={currentUser.error} onRetry={() => void currentUser.refetch()} />
        </div>
      )}

      {currentUser.isSuccess && currentUser.data === null && (
        <p className="mt-4 text-muted">Chưa đăng nhập.</p>
      )}

      {currentUser.isSuccess && currentUser.data !== null && (
        <dl className="mt-4 grid max-w-md grid-cols-[auto_1fr] gap-x-4 gap-y-2 rounded-md border border-border bg-white p-4">
          <dt className="text-muted">Email</dt>
          <dd className="break-all">{currentUser.data.email}</dd>
          <dt className="text-muted">Họ tên</dt>
          <dd>{currentUser.data.fullName}</dd>
          <dt className="text-muted">Vai trò</dt>
          <dd>{roleNames[currentUser.data.role] ?? currentUser.data.role}</dd>
        </dl>
      )}
    </section>
  )
}
