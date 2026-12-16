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
  cart_full: 'Giỏ hàng đã có 20 loại sản phẩm, là mức tối đa. Hãy xóa bớt một loại rồi thêm lại.',
  out_of_stock:
    'Không có kho nào đủ hàng cho cả đơn. Mỗi đơn được giao từ một kho duy nhất, nên bạn hãy giảm số lượng hoặc tách thành nhiều đơn.',
  sku_unavailable: 'Một số sản phẩm vừa ngừng bán nên chưa thể đặt hàng.',
  too_many_pending_orders: 'Bạn đang có 3 đơn chưa thanh toán, là mức tối đa. Hãy hủy bớt một đơn rồi đặt lại.',
  idempotency_key_reused: 'Lần đặt hàng trước của bạn có thể đã thành công. Hãy xem lại đơn của bạn trước khi đặt tiếp.',
  invalid_status: 'Đơn hàng đã đổi trạng thái nên không thể thực hiện thao tác này.',
}

const fallback = 'Đã có lỗi xảy ra. Vui lòng thử lại.'

/** The message to show for any error thrown by an API call. */
export function errorMessage(error: unknown): string {
  return error instanceof ApiError ? (messages[error.code] ?? fallback) : fallback
}
