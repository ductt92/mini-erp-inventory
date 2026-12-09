<!-- Danh sách mục điều hướng theo nhóm; dùng ở thanh bên (máy tính) và ngăn kéo menu (điện thoại). -->
<script setup lang="ts">
export interface NavItem { path: string; title: string; icon: string }
export interface NavGroup { group: string; items: NavItem[] }

defineProps<{ groups: NavGroup[]; active: string }>()
defineEmits<{ (e: 'navigate'): void }>()
</script>

<template>
  <nav class="nav" aria-label="Điều hướng chính">
    <template v-for="g in groups" :key="g.group">
      <div v-if="g.group" class="nav__group eyebrow">{{ g.group }}</div>
      <router-link v-for="i in g.items" :key="i.path" :to="i.path" :class="{ 'is-on': active === i.path }"
                   :aria-current="active === i.path ? 'page' : undefined" @click="$emit('navigate')">
        <el-icon><component :is="i.icon" /></el-icon><span>{{ i.title }}</span>
      </router-link>
    </template>
  </nav>
</template>
