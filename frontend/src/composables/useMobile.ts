import { ref } from 'vue'

/** true khi màn hẹp (điện thoại): form chuyển nhãn lên trên, hộp thoại chiếm gần hết màn. Dùng chung một matchMedia. */
const query = typeof window !== 'undefined' ? window.matchMedia('(max-width: 640px)') : null
const isMobile = ref(query?.matches ?? false)
query?.addEventListener('change', (e) => (isMobile.value = e.matches))

export function useMobile() {
  return isMobile
}
