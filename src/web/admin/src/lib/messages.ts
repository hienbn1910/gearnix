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
  invalid_category_parent:
    'Danh mục chỉ có tối đa 2 cấp: danh mục cha phải là một danh mục cấp 1 khác, và danh mục đang có danh mục con thì không thể có danh mục cha.',
  category_not_found: 'Danh mục không tồn tại. Vui lòng tải lại trang.',
  sku_code_taken: 'Mã SKU này đã được dùng cho một SKU khác.',
  slug_conflict: 'Một mục cùng tên vừa được tạo cùng lúc. Vui lòng thử lại.',
  warehouse_code_taken: 'Mã kho này đã được dùng cho một kho khác.',
  warehouse_not_found: 'Kho không tồn tại. Vui lòng tải lại trang.',
  sku_not_found: 'Có SKU không tồn tại. Vui lòng chọn lại SKU.',
  stock_item_not_found: 'Kho này chưa có hàng của SKU đã chọn, nên không điều chỉnh được.',
  invalid_status: 'Đơn hàng đã đổi trạng thái nên không thể thực hiện thao tác này.',
  adjustment_below_reserved: 'Không thể giảm xuống dưới số hàng đã giữ cho đơn hàng.',
}

const fallback = 'Đã có lỗi xảy ra. Vui lòng thử lại.'

/** The message to show for any error thrown by an API call. */
export function errorMessage(error: unknown): string {
  return error instanceof ApiError ? (messages[error.code] ?? fallback) : fallback
}
