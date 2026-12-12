// =============================================
// lib/api.js — Smart API & Authentication Helper
// =============================================

let cachedApiBase = null;

export async function getApiBase() {
  if (cachedApiBase) return cachedApiBase;
  if (typeof window === 'undefined') return 'http://localhost:5005/api';

  // Môi trường Dev chạy Next.js trực tiếp (npm run dev cổng 3000)
  if (window.location.port === '3000') {
    cachedApiBase = 'http://localhost:5005/api';
    return cachedApiBase;
  }

  // Chạy qua IIS (bất kỳ port nào: 80, 810, 443, v.v.):
  // Dùng window.location.origin để giữ nguyên đúng IP và Port đang truy cập
  cachedApiBase = `${window.location.origin}/api`;
  return cachedApiBase;
}

// Session Management
export function getAuthSession() {
  if (typeof window === 'undefined') return null;
  const token = localStorage.getItem('zk_token');
  const userStr = localStorage.getItem('zk_user');
  if (!token || !userStr) return null;
  try {
    return { token, user: JSON.parse(userStr) };
  } catch {
    return null;
  }
}

export function setAuthSession(token, user) {
  if (typeof window === 'undefined') return;
  localStorage.setItem('zk_token', token);
  localStorage.setItem('zk_user', JSON.stringify(user));
}

export function clearAuthSession() {
  if (typeof window === 'undefined') return;
  localStorage.removeItem('zk_token');
  localStorage.removeItem('zk_user');
}

// API Client Helper
export const API = {
  async get(endpoint) {
    try {
      const session = getAuthSession();
      const apiBase = await getApiBase();
      let res = await fetch(`${apiBase}${endpoint}`, {
        headers: {
          'Content-Type': 'application/json',
          ...(session?.token ? { 'Authorization': `Bearer ${session.token}` } : {})
        }
      }).catch(() => null);

      if (!res) return { ok: false, status: 0, data: { success: false, message: 'Không kết nối được Backend C# API' } };
      
      const contentType = res.headers.get("content-type");
      if (contentType && contentType.includes("application/json")) {
        const data = await res.json();
        return { ok: res.ok, status: res.status, data };
      } else {
        const text = await res.text();
        return { ok: res.ok, status: res.status, data: { success: false, message: `Lỗi Server (${res.status}): ${text.substring(0, 100)}...` } };
      }
    } catch (err) {
      return { ok: false, status: 0, data: { success: false, message: err.message } };
    }
  },

  async post(endpoint, body) {
    try {
      const session = getAuthSession();
      const apiBase = await getApiBase();
      let res = await fetch(`${apiBase}${endpoint}`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          ...(session?.token ? { 'Authorization': `Bearer ${session.token}` } : {})
        },
        body: JSON.stringify(body)
      }).catch(() => null);

      if (!res) return { ok: false, status: 0, data: { success: false, message: 'Không kết nối được Backend C# API' } };
      
      const contentType = res.headers.get("content-type");
      if (contentType && contentType.includes("application/json")) {
        const data = await res.json();
        return { ok: res.ok, status: res.status, data };
      } else {
        const text = await res.text();
        return { ok: res.ok, status: res.status, data: { success: false, message: `Lỗi Server (${res.status}): ${text.substring(0, 100)}...` } };
      }
    } catch (err) {
      return { ok: false, status: 0, data: { success: false, message: err.message } };
    }
  },

  async put(endpoint, body) {
    try {
      const session = getAuthSession();
      const apiBase = await getApiBase();
      let res = await fetch(`${apiBase}${endpoint}`, {
        method: 'PUT',
        headers: {
          'Content-Type': 'application/json',
          ...(session?.token ? { 'Authorization': `Bearer ${session.token}` } : {})
        },
        body: JSON.stringify(body)
      }).catch(() => null);

      if (!res) return { ok: false, status: 0, data: { success: false, message: 'Không kết nối được Backend C# API' } };
      
      const contentType = res.headers.get("content-type");
      if (contentType && contentType.includes("application/json")) {
        const data = await res.json();
        return { ok: res.ok, status: res.status, data };
      } else {
        const text = await res.text();
        return { ok: res.ok, status: res.status, data: { success: false, message: `Lỗi Server (${res.status}): ${text.substring(0, 100)}...` } };
      }
    } catch (err) {
      return { ok: false, status: 0, data: { success: false, message: err.message } };
    }
  },

  async delete(endpoint) {
    try {
      const session = getAuthSession();
      const apiBase = await getApiBase();
      let res = await fetch(`${apiBase}${endpoint}`, {
        method: 'DELETE',
        headers: {
          'Content-Type': 'application/json',
          ...(session?.token ? { 'Authorization': `Bearer ${session.token}` } : {})
        }
      }).catch(() => null);

      if (!res) return { ok: false, status: 0, data: { success: false, message: 'Không kết nối được Backend C# API' } };
      
      const contentType = res.headers.get("content-type");
      if (contentType && contentType.includes("application/json")) {
        const data = await res.json();
        return { ok: res.ok, status: res.status, data };
      } else {
        const text = await res.text();
        return { ok: res.ok, status: res.status, data: { success: false, message: `Lỗi Server (${res.status}): ${text.substring(0, 100)}...` } };
      }
    } catch (err) {
      return { ok: false, status: 0, data: { success: false, message: err.message } };
    }
  }
};

// Database Service Helpers
export const DB = {
  async loadUsers() {
    const res = await API.get('/students');
    if (res.ok && res.data && res.data.success && Array.isArray(res.data.data)) {
      return res.data.data.map(u => {
        const isSuccess = u.synced === true || u.synced === 1 || u.syncStatus === 1 || u.syncStatus === 'Success';
        const isFailed = u.syncStatus === 2 || u.syncStatus === 'Failed';
        const statusCode = isSuccess ? 1 : (isFailed ? 2 : 0);

        return {
          id: u.id,
          pin: u.pin,
          name: u.name,
          mssv: u.mssv || '',
          className: u.className || '',
          dob: u.dob || '',
          privilege: u.privilege ?? 0,
          password: u.password || '',
          cardNumber: u.cardNumber || '',
          enabled: u.enabled !== false,
          hasFace: u.hasFace === true,
          facePhoto: u.facePhoto || null,
          synced: isSuccess,
          syncStatus: isSuccess ? 'Success' : (isFailed ? 'Failed' : 'Pending'),
          syncStatusCode: statusCode,
          syncError: u.syncError || null,
          lastSyncTime: u.lastSyncTime || null
        };
      });
    }
    return [];
  },

  async saveBatch(users) {
    if (!users || users.length === 0) return { ok: true, data: { success: true } };
    const payload = users.map(u => ({
      id: u.id,
      pin: u.pin,
      name: u.name,
      mssv: u.mssv || '',
      className: u.className || '',
      dob: u.dob || '',
      privilege: u.privilege ?? 0,
      password: u.password || '',
      cardNumber: u.cardNumber || '',
      enabled: u.enabled !== false,
      synced: u.synced || false,
      syncStatus: u.syncStatusCode ?? (u.synced ? 1 : 0)
    }));
    return await API.post('/students/batch', payload);
  },

  async loadSyncHistory() {
    const res = await API.get('/students/sync-history');
    if (res.ok && res.data && res.data.success && Array.isArray(res.data.data)) {
      return res.data.data;
    }
    return [];
  }
};
