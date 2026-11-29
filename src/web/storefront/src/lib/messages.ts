import { ApiError } from '../api/client'

// Vietnamese text for the API's error codes (Workflow.md §9). The API's own English text is never shown.
const messages: Record<string, string> = {
  network_error: 'Không kết nối được máy chủ. Vui lòng kiểm tra mạng rồi thử lại.',
  internal_error: 'Máy chủ đang gặp lỗi. Vui lòng thử lại sau.',
  service_unavailable: 'Hệ thống đang tạm ngưng. Vui lòng thử lại sau ít phút.',
  database_unavailable: 'Hệ thống đang tạm ngưng. Vui lòng thử lại sau ít phút.',
  rate_limited: 'Bạn thao tác quá nhanh. Vui lòng đợi một chút rồi thử lại.',
  validation_failed: 'Thông tin chưa hợp lệ. Vui lòng kiểm tra lại các ô được đánh dấu.',
  unauthorized: 'Bạn cần đăng nhập để tiếp tục.',
  forbidden: 'Bạn không có quyền thực hiện thao tác này.',
  not_found: 'Không tìm thấy nội dung bạn cần.',
  conflict: 'Dữ liệu vừa bị thay đổi. Vui lòng tải lại trang.',
  csrf_header_missing: 'Yêu cầu bị từ chối. Vui lòng tải lại trang rồi thử lại.',
  invalid_credentials: 'Email hoặc mật khẩu không đúng.',
  email_taken: 'Email này đã được đăng ký.',
}

const fallback = 'Đã có lỗi xảy ra. Vui lòng thử lại.'

/** The message to show for any error thrown by an API call. */
export function errorMessage(error: unknown): string {
  return error instanceof ApiError ? (messages[error.code] ?? fallback) : fallback
}
