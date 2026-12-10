import axios, { AxiosError } from 'axios'
import { ElMessage } from 'element-plus'

export const http = axios.create({ baseURL: `${import.meta.env.BASE_URL}api`, timeout: 20000 })

http.interceptors.request.use((config) => {
  const token = localStorage.getItem('token')
  if (token) config.headers.Authorization = `Bearer ${token}`
  return config
})

interface ProblemDetails {
  title?: string
  detail?: string
  errors?: Record<string, string[]>
}

/** Lấy thông báo lỗi dễ đọc từ ProblemDetails trả về bởi API. */
export function errorMessage(err: unknown): string {
  const e = err as AxiosError<ProblemDetails>
  const p = e.response?.data
  if (p?.errors) return Object.values(p.errors).flat().join(' • ')
  return p?.detail || p?.title || e.message || 'Có lỗi xảy ra'
}

http.interceptors.response.use(
  (r) => r,
  (err: AxiosError<ProblemDetails>) => {
    if (err.response?.status === 401 && !err.config?.url?.includes('/auth/login')) {
      localStorage.removeItem('token')
      localStorage.removeItem('user')
      // về trang đăng nhập của app, kể cả khi chạy dưới đường dẫn con (/mini-erp/)
      const login = `${import.meta.env.BASE_URL}login`
      if (location.pathname !== login) location.href = login
    } else if (err.response?.status === 403) {
      ElMessage.error('Bạn không có quyền thực hiện thao tác này')
    }
    return Promise.reject(err)
  }
)
