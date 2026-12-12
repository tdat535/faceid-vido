'use client';

import React, { useState, useEffect, useRef } from 'react';
import { useRouter } from 'next/navigation';
import * as XLSX from 'xlsx';
import {
  Users,
  Camera,
  Cpu,
  RefreshCw,
  Plus,
  Search,
  Edit,
  Trash2,
  Play,
  AlertTriangle,
  Download,
  History,
  FileSpreadsheet,
  Power,
  Clock,
  Wifi,
  Upload,
  UserCheck,
  Server,
  WifiOff
} from 'lucide-react';

import Sidebar from '@/components/Sidebar';
import Topbar from '@/components/Topbar';
import ToastContainer from '@/components/ToastContainer';
import ModalUser from '@/components/ModalUser';
import ModalExcelPreview from '@/components/ModalExcelPreview';
import ModalSyncHistory from '@/components/ModalSyncHistory';
import ModalQuickAddUser from '@/components/ModalQuickAddUser';
import EmployeesView from '@/components/EmployeesView';
import { DB, API, getAuthSession, clearAuthSession } from '@/lib/api';

let toastCounter = 0;
function getToastId() {
  toastCounter = (toastCounter + 1) % 1000000;
  return `toast_${toastCounter}`;
}

export default function MainPage() {
  const router = useRouter();

  // Authentication State
  const [userSession, setUserSession] = useState(null);

  // App State
  const [currentView, setCurrentView] = useState('dashboard');
  const [isSidebarOpen, setIsSidebarOpen] = useState(false);
  const [users, setUsers] = useState([]);
  const [employees, setEmployees] = useState([]);
  const [searchQuery, setSearchQuery] = useState('');
  const [debouncedSearchQuery, setDebouncedSearchQuery] = useState('');
  const [userFilter, setUserFilter] = useState('all');
  const [classFilter, setClassFilter] = useState('all');
  const [sortOrder, setSortOrder] = useState('default');
  const [toasts, setToasts] = useState([]);

  // Pagination State
  const [currentPage, setCurrentPage] = useState(1);
  const rowsPerPage = 50;

  // Device Live State
  const [deviceConfig, setDeviceConfig] = useState({
    ip: '192.168.1.201',
    port: 4370,
    commKey: 0,
    machineNumber: 1,
    connType: 'tcp'
  });

  const [allDevicesStatus, setAllDevicesStatus] = useState([]);
  const [deviceStatus, setDeviceStatus] = useState({
    connected: false,
    loading: false,
    info: null
  });

  // Modal States
  const [isUserModalOpen, setIsUserModalOpen] = useState(false);
  const [isQuickAddModalOpen, setIsQuickAddModalOpen] = useState(false);
  const [editingUser, setEditingUser] = useState(null);
  const [isExcelModalOpen, setIsExcelModalOpen] = useState(false);
  const [excelActionType, setExcelActionType] = useState('import');
  const [excelDraft, setExcelDraft] = useState([]);
  const [attendanceLogs, setAttendanceLogs] = useState([]);
  const [logDateFilter, setLogDateFilter] = useState('');
  const [logMonthExport, setLogMonthExport] = useState(() => {
    const now = new Date();
    return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}`;
  });
  const [isExportingMonth, setIsExportingMonth] = useState(false);
  const [activeShift, setActiveShift] = useState('all');
  const [logsPage, setLogsPage] = useState(1);
  const logsPageSize = 50;
  const [isSyncHistoryOpen, setIsSyncHistoryOpen] = useState(false);
  const [syncHistoryData, setSyncHistoryData] = useState([]);
  const [nextPinForModal, setNextPinForModal] = useState('8816001');

  // Capture / Photo State
  const [selectedUserId, setSelectedUserId] = useState('');
  const [photoUserSearchQuery, setPhotoUserSearchQuery] = useState('');
  const [debouncedPhotoSearch, setDebouncedPhotoSearch] = useState('');
  const [capturedPhoto, setCapturedPhoto] = useState(null);
  const [selectedFileName, setSelectedFileName] = useState('');
  const fileInputRef = useRef(null);
  const batchFileInputRef = useRef(null);
  const [isBatchUploading, setIsBatchUploading] = useState(false);

  // Sync Progress State
  const [isSyncing, setIsSyncing] = useState(false);
  const [syncProgress, setSyncProgress] = useState(0);


  // Toast Helper
  const showToast = (message, type = 'success') => {
    const id = getToastId();
    setToasts(prev => [...prev, { id, message, type }]);
    setTimeout(() => {
      setToasts(prev => prev.filter(t => t.id !== id));
    }, 4000);
  };

  const loadInitialUsers = async () => {
    const dbUsers = await DB.loadUsers();
    setUsers(dbUsers);
    try {
      const empRes = await API.get('/employees');
      if (empRes.ok && empRes.data?.data) {
        setEmployees(empRes.data.data);
      }
    } catch { }
    return dbUsers;
  };

  const fetchAllDevicesStatus = async () => {
    const res = await API.get('/device/all-status');
    if (res.ok && res.data && res.data.data) {
      setAllDevicesStatus(res.data.data);
      const hasAnyConnected = res.data.data.some(d => d.connected);
      setDeviceStatus(prev => ({
        ...prev,
        connected: hasAnyConnected,
        info: hasAnyConnected ? res.data.data.find(d => d.connected).info : null
      }));
    }
  };

  useEffect(() => {
    const handler = setTimeout(() => {
      setDebouncedSearchQuery(searchQuery);
      setCurrentPage(1);
    }, 300);
    return () => clearTimeout(handler);
  }, [searchQuery]);

  useEffect(() => {
    const handler = setTimeout(() => {
      setDebouncedPhotoSearch(photoUserSearchQuery);
    }, 300);
    return () => clearTimeout(handler);
  }, [photoUserSearchQuery]);


  // 1. Auth Guard Check & Initial Data Loading
  useEffect(() => {
    const session = getAuthSession();
    if (!session) {
      router.push('/login');
      return;
    }

    queueMicrotask(() => {
      setUserSession(session.user);
    });

    const initData = async () => {
      await loadInitialUsers();

      await fetchAllDevicesStatus();
      const statusRes = await API.get('/device/status');
      if (statusRes.ok && statusRes.data) {
        setDeviceStatus(prev => ({
          ...prev,
          connected: !!statusRes.data.connected
        }));

        if (statusRes.data.connected) {
          const infoRes = await API.get('/device/info');
          if (infoRes.ok && infoRes.data && infoRes.data.data) {
            setDeviceStatus(prev => ({
              ...prev,
              connected: true,
              info: infoRes.data.data
            }));
          }
        }
      }
    };

    initData();
  }, [router]);

  const handleLogout = () => {
    clearAuthSession();
    router.push('/login');
  };

  const fetchDeviceInfo = async () => {
    const infoRes = await API.get('/device/info');
    if (infoRes.ok && infoRes.data && infoRes.data.data) {
      setDeviceStatus(prev => ({
        ...prev,
        connected: true,
        info: infoRes.data.data
      }));
    }
  };

  // Device Handlers
  const handleConnectDevice = async () => {
    setDeviceStatus(prev => ({ ...prev, loading: true }));
    try {
      const res = await API.post('/device/connect', {
        ip: deviceConfig.ip.trim(),
        port: parseInt(deviceConfig.port) || 4370,
        commKey: parseInt(deviceConfig.commKey) || 0,
        machineNumber: parseInt(deviceConfig.machineNumber) || 1
      });

      if (res.ok && res.data.success) {
        showToast('🎉 Kết nối thiết bị ZKTeco thành công!');
        setDeviceStatus({
          connected: true,
          loading: false,
          info: res.data.deviceInfo || null
        });
        await fetchDeviceInfo();
      } else {
        showToast(`❌ Kết nối thất bại: ${res.data?.message || 'Vui lòng kiểm tra cáp mạng và địa chỉ IP thiết bị'}`, 'error');
        setDeviceStatus(prev => ({ ...prev, connected: false, loading: false }));
      }
    } catch (err) {
      showToast(`❌ Lỗi kết nối: ${err.message}`, 'error');
      setDeviceStatus(prev => ({ ...prev, connected: false, loading: false }));
    }
  };

  const handleDisconnectDevice = async () => {
    await API.post('/device/disconnect', {});
    setDeviceStatus({ connected: false, loading: false, info: null });
    showToast('Đã ngắt kết nối thiết bị ZKTeco', 'warning');
  };

  const handleSyncTime = async () => {
    const res = await API.post('/device/sync-time', {});
    if (res.ok && res.data.success) {
      showToast('🎉 Đã đồng bộ thời gian máy tính xuống máy ZKTeco thành công!');
    } else {
      showToast(`Lỗi đồng bộ thời gian: ${res.data?.message || 'Chưa kết nối thiết bị'}`, 'error');
    }
  };

  const handleRestartDevice = async () => {
    if (!confirm('Bạn có chắc chắn muốn khởi động lại máy quét ZKTeco?')) return;
    const res = await API.post('/device/restart', {});
    if (res.ok) {
      showToast('Đang gửi lệnh khởi động lại thiết bị ZKTeco...');
      setDeviceStatus({ connected: false, loading: false, info: null });
    }
  };

  // Filtered Users List
  const filteredUsers = users.filter(u => {
    const q = debouncedSearchQuery.toLowerCase().trim();
    const matchSearch = !q || (u.name && u.name.toLowerCase().includes(q)) || (u.pin && u.pin.includes(q)) || (u.mssv && u.mssv.includes(q));

    if (!matchSearch) return false;

    if (classFilter !== 'all') {
      if (u.className !== classFilter) return false;
    }

    if (userFilter === 'unsynced') return !u.synced || u.syncStatusCode !== 1;
    if (userFilter === 'failed') return u.syncStatusCode === 2;
    if (userFilter === 'face') return u.hasFace;
    if (userFilter === 'no_face') return !u.hasFace;
    if (userFilter === 'admin') return u.privilege >= 3;
    return true;
  });

  if (sortOrder === 'asc') {
    filteredUsers.sort((a, b) => (a.name || '').localeCompare(b.name || ''));
  } else if (sortOrder === 'desc') {
    filteredUsers.sort((a, b) => (b.name || '').localeCompare(a.name || ''));
  } else if (sortOrder === 'pin_asc') {
    filteredUsers.sort((a, b) => String(a.pin || '').localeCompare(String(b.pin || ''), undefined, { numeric: true }));
  } else if (sortOrder === 'pin_desc') {
    filteredUsers.sort((a, b) => String(b.pin || '').localeCompare(String(a.pin || ''), undefined, { numeric: true }));
  }

  // Pagination logic
  const totalPages = Math.ceil(filteredUsers.length / rowsPerPage);
  const paginatedUsers = filteredUsers.slice((currentPage - 1) * rowsPerPage, currentPage * rowsPerPage);

  // Save / Update User
  const handleSaveUser = async (userForm) => {
    let updatedList = [...users];
    const idx = updatedList.findIndex(u => u.pin == userForm.pin);
    let userToSave = null;

    if (idx >= 0) {
      userToSave = {
        ...updatedList[idx],
        ...userForm,
        synced: false,
        syncStatus: 'Pending',
        syncStatusCode: 0,
        syncError: null
      };
      updatedList[idx] = userToSave;
    } else {
      userToSave = {
        id: `u_${Date.now()}`,
        ...userForm,
        synced: false,
        syncStatus: 'Pending',
        syncStatusCode: 0,
        syncError: null
      };
      updatedList.push(userToSave);
    }

    setUsers(updatedList);
    setIsUserModalOpen(false);
    setEditingUser(null);

    const payload = {
      id: userToSave.id,
      pin: userToSave.pin,
      name: userToSave.name,
      mssv: userToSave.mssv || '',
      className: userToSave.className || '',
      dob: userToSave.dob || '',
      privilege: userToSave.privilege ?? 0,
      password: userToSave.password || '',
      cardNumber: userToSave.cardNumber || '',
      enabled: userToSave.enabled !== false,
      synced: userToSave.synced,
      syncStatus: userToSave.syncStatusCode
    };

    // Chỉ gọi lưu 1 user lên Backend (giảm tải MySQL)
    const res = await API.post('/students', payload);
    if (res.ok) {
      showToast('Lưu thông tin người dùng vào CSDL MySQL thành công!');
    } else {
      showToast(`Cập nhật giao diện thành công nhưng lỗi CSDL: ${res.data?.message}`, 'error');
    }
  };

  // Delete User
  const handleDeleteUser = async (userPin) => {
    const pin = typeof userPin === 'object' ? userPin.pin : userPin;
    const id = typeof userPin === 'object' ? userPin.id : pin;
    if (!confirm(`Bạn có chắc chắn muốn xóa người dùng PIN ${pin}?`)) return;

    const updatedList = users.filter(u => u.pin != pin);
    setUsers(updatedList);

    // 1. Xóa khỏi Database MySQL (/api/students)
    await API.delete(`/students/${id || pin}`);

    // 2. Nếu máy quét ZKTeco đang kết nối, xóa luôn trên bộ nhớ máy (/api/users)
    if (deviceStatus.connected) {
      await API.delete(`/users/${pin}`);
    }

    showToast(`Đã xóa người dùng PIN ${pin} khỏi CSDL MySQL & Máy quét!`, 'warning');
  };

  // Excel Upload & Read Preview
  const handleExcelFileUpload = (e) => {
    const file = e.target.files[0];
    if (!file) return;

    const reader = new FileReader();
    reader.onload = function (evt) {
      try {
        const data = new Uint8Array(evt.target.result);
        const workbook = XLSX.read(data, { type: 'array' });
        const firstSheet = workbook.Sheets[workbook.SheetNames[0]];
        const json = XLSX.utils.sheet_to_json(firstSheet, { defval: '' });

        if (!json || json.length === 0) {
          showToast('File Excel rỗng!', 'error');
          return;
        }

        const draft = [];
        json.forEach((row, idx) => {
          const getVal = (keys) => {
            const k = Object.keys(row).find(key => keys.includes(key.toLowerCase().trim()));
            return k ? row[k] : null;
          };

          const cleanStr = (v) => String(v || '').trim().replace(/[\r\n\t]/g, '');
          const cleanID = (v) => String(v || '').replace(/[^a-zA-Z0-9]/g, '');

          const name = cleanStr(getVal(['name', 'tên', 'ten', 'họ tên', 'họ và tên', 'ho ten', 'ho va ten', 'tên học sinh', 'tên sinh viên', 'tên nhân viên', 'full name', 'fullname']));
          if (!name) return;

          const rawPin = getVal(['pin', 'id', 'mã', 'ma', 'mã định danh', 'ma dinh danh']);
          const pin = rawPin ? cleanID(rawPin) : '';

          draft.push({
            draftId: `draft_${idx + 1}`,
            pin: pin.substring(0, 24),
            name: name.substring(0, 100),
            mssv: cleanStr(getVal(['mssv', 'mã sv', 'ma sv', 'mã sinh viên', 'ma sinh vien'])).substring(0, 20),
            className: cleanStr(getVal(['class', 'lớp', 'lop', 'tên lớp', 'ten lop'])).substring(0, 50),
            dob: cleanStr(getVal(['dob', 'ngày sinh', 'ngay sinh', 'năm sinh', 'nam sinh'])).substring(0, 20),
            cardNumber: cleanID(getVal(['card', 'thẻ', 'số thẻ', 'so the', 'mã thẻ', 'ma the'])).substring(0, 50),
            privilege: parseInt(getVal(['privilege', 'quyền', 'quyen'])) || 0,
            enabled: true
          });
        });

        if (draft.length === 0) {
          showToast('Không tìm thấy dòng dữ liệu có Tên hợp lệ!', 'error');
          return;
        }

        setExcelDraft(draft);
        setIsExcelModalOpen(true);
      } catch (err) {
        showToast('Lỗi khi đọc file Excel: ' + err.message, 'error');
      }
    };
    reader.readAsArrayBuffer(file);
    e.target.value = '';
  };

  // Tự động tìm PIN lớn nhất trong CSDL + 1 (bỏ số đuôi 6)
  const getNextAvailablePin = (userList) => {
    const list = userList || users;
    if (!list || list.length === 0) return '8816001';
    const numericPins = list.map(u => parseInt(u.pin)).filter(n => !isNaN(n) && n > 0);
    if (numericPins.length === 0) return '8816001';
    let maxPin = Math.max(...numericPins);
    let next = maxPin + 1;
    while (String(next).endsWith('6')) {
      next++;
    }
    return String(next);
  };

  // Fetch users mới nhất từ server trước khi mở modal thêm user
  // → tránh PIN bị trùng khi nhiều client đang mở webapp cùng lúc
  const handleOpenAddUserModal = async () => {
    const freshUsers = await loadInitialUsers();
    setEditingUser(null);
    setNextPinForModal(getNextAvailablePin(freshUsers));
    setIsUserModalOpen(true);
  };

  // Generate PIN skipping '6' in Excel Modal
  const handleGeneratePins = (startPinValue) => {
    if (!excelDraft || excelDraft.length === 0) return;

    let currentNum = parseInt(startPinValue) || parseInt(getNextAvailablePin()) || 8816001;
    const updatedDraft = excelDraft.map(u => {
      while (String(currentNum).endsWith('6')) {
        currentNum++;
      }
      const newPin = String(currentNum);
      currentNum++;
      return { ...u, pin: newPin };
    });

    setExcelDraft(updatedDraft);
    showToast(`🎉 Đã tạo mã PIN liên tục (bỏ tất cả số đuôi 6) bắt đầu từ ${startPinValue || currentNum} cho ${updatedDraft.length} người dùng!`);
  };

  // Confirm Excel Import & Save to MySQL
  const handleConfirmExcelImport = async () => {
    if (!excelDraft || excelDraft.length === 0) return;

    // Kiểm tra xem có dòng nào thiếu PIN không
    const missingPinCount = excelDraft.filter(u => !u.pin || String(u.pin).trim() === '').length;
    if (missingPinCount > 0) {
      showToast(`⚠️ Có ${missingPinCount}/${excelDraft.length} người dùng chưa có mã PIN! Vui lòng bấm "🎲 Generate PIN" trước khi nhập vào Database.`, 'warning');
      return;
    }

    const count = excelDraft.length;
    showToast(`⏳ Đang lưu ${count} người dùng từ Excel vào CSDL MySQL...`);

    const payload = excelDraft.map(u => ({
      id: `u_${u.pin}`,
      pin: String(u.pin),
      name: u.name,
      mssv: u.mssv || '',
      className: u.className || '',
      dob: u.dob || '',
      privilege: u.privilege ?? 0,
      password: u.password || '',
      cardNumber: u.cardNumber || '',
      enabled: u.enabled !== false,
      synced: false,
      syncStatus: 0
    }));

    const res = await API.post('/students/batch', payload);
    setIsExcelModalOpen(false);

    if (res && res.ok && res.data && res.data.success) {
      showToast(`🎉 Đã lưu thành công ${count} người dùng từ Excel vào Database MySQL Server!`);
      setExcelDraft([]);
      await loadInitialUsers();
    } else {
      showToast(`⚠️ Lỗi lưu MySQL: ${res?.data?.message || 'Không thể kết nối Backend API'}`, 'error');
    }
  };

  // Confirm Excel Update & Save to MySQL
  const handleConfirmExcelUpdate = async () => {
    if (!excelDraft || excelDraft.length === 0) return;

    const missingPinCount = excelDraft.filter(u => !u.pin || String(u.pin).trim() === '').length;
    if (missingPinCount > 0) {
      showToast(`⚠️ Có ${missingPinCount}/${excelDraft.length} người dùng chưa có mã PIN! Vui lòng bổ sung mã PIN trong file Excel để cập nhật.`, 'error');
      return;
    }

    const count = excelDraft.length;
    showToast(`⏳ Đang cập nhật ${count} người dùng từ Excel vào CSDL MySQL...`);

    const payload = excelDraft.map(u => ({
      pin: String(u.pin),
      name: u.name,
      mssv: u.mssv || '',
      className: u.className || '',
      dob: u.dob || ''
    }));

    const res = await API.post('/students/batch-update', payload);
    setIsExcelModalOpen(false);

    if (res && res.ok && res.data && res.data.success) {
      showToast(`🎉 ${res.data.message || 'Cập nhật thành công!'}`);
      setExcelDraft([]);
      await loadInitialUsers();
    } else {
      showToast(`⚠️ Lỗi cập nhật: ${res?.data?.message || 'Không thể kết nối Backend API'}`, 'error');
    }
  };

  // Sync Logic
  const handleStartSync = async (failedOnly = false, forceAll = false) => {
    let targetUsers = [];
    if (forceAll) {
      targetUsers = users;
    } else if (failedOnly) {
      targetUsers = users.filter(u => u.syncStatusCode === 2);
    } else {
      targetUsers = users.filter(u => (!u.synced || u.syncStatusCode !== 1));
    }

    if (targetUsers.length === 0) {
      showToast('Không có người dùng nào cần đồng bộ!', 'warning');
      return;
    }

    setIsSyncing(true);
    setSyncProgress(10);

    try {
      // 1. Kiểm tra nếu chưa kết nối thiết bị ZKTeco
      if (!deviceStatus.connected) {
        showToast('⚠️ Chưa kết nối máy quét ZKTeco! Vui lòng vào trang Kết nối thiết bị để kết nối trước.', 'warning');
        setCurrentView('device');
        setIsSyncing(false);
        return;
      }

      let totalSuccess = 0;
      let totalFailed = 0;
      const CHUNK_SIZE = 10;
      let hasError = false;

      for (let i = 0; i < targetUsers.length; i += CHUNK_SIZE) {
        const chunk = targetUsers.slice(i, i + CHUNK_SIZE);
        const res = await API.post('/users/sync-batch', chunk);

        if (res.ok && res.data && res.data.success) {
          totalSuccess += res.data.successCount;
          totalFailed += res.data.failedCount;
        } else {
          const errorMsg = res.data?.message || res.data?.title || 'Chưa kết nối thiết bị ZKTeco hoặc lỗi SDK';
          showToast(`❌ Lỗi đồng bộ: ${errorMsg}`, 'error');
          hasError = true;
          break; // Stop syncing if there's a critical error (like device disconnected)
        }

        setSyncProgress(Math.round(((i + chunk.length) / targetUsers.length) * 100));
      }

      if (!hasError) {
        showToast(`🎉 Đồng bộ hoàn tất: ${totalSuccess} thành công, ${totalFailed} thất bại`);
      }

      loadInitialUsers(); // Refresh trạng thái từ MySQL
    } catch (err) {
      showToast(`❌ Lỗi hệ thống: ${err.message}`, 'error');
    } finally {
      setTimeout(() => setIsSyncing(false), 500);
    }
  };

  const handleCrossSyncFaces = async () => {
    if (!deviceStatus.connected) {
      showToast('⚠️ Vui lòng kết nối thiết bị ZKTeco trước khi đồng bộ chéo!', 'warning');
      setCurrentView('device');
      return;
    }

    setIsSyncing(true);
    showToast('🔄 Đang kiểm tra và đồng bộ chéo khuôn mặt giữa các máy quét...');
    setSyncProgress(20);

    try {
      const res = await API.post('/face/sync-all', {});
      setSyncProgress(100);

      if (res.ok && res.data && res.data.success) {
        showToast(`🎉 ${res.data.message}`);
        if (res.data.details && res.data.details.length > 0) {
          console.log("Chi tiết đồng bộ chéo:", res.data.details);
        }
      } else {
        showToast(`❌ Lỗi đồng bộ chéo: ${res.data?.message || 'Lỗi không xác định'}`, 'error');
      }
    } catch (err) {
      showToast(`❌ Lỗi hệ thống: ${err.message}`, 'error');
    } finally {
      setTimeout(() => setIsSyncing(false), 500);
    }
  };

  // Compare device RAM users with MySQL DB users and clean up obsolete users
  const handleCleanDeviceUsers = async () => {
    if (!deviceStatus.connected) {
      showToast('⚠️ Vui lòng kết nối thiết bị ZKTeco trước khi dọn dẹp!', 'warning');
      setCurrentView('device');
      return;
    }

    setIsSyncing(true);
    showToast('🔍 Đang đối soát danh sách người dùng giữa Máy quét ZKTeco và MySQL DB...');

    try {
      const res = await API.get('/users');
      if (res.ok && res.data && Array.isArray(res.data.data)) {
        const deviceUsers = res.data.data;
        const dbPins = new Set(users.map(u => String(u.pin)));

        // Tìm các PIN có trên máy quét nhưng KHÔNG có trong CSDL MySQL
        const obsoleteUsers = deviceUsers.filter(du => !dbPins.has(String(du.pin)));

        if (obsoleteUsers.length === 0) {
          showToast('🎉 Danh sách trên máy quét ZKTeco đã khớp 100% với CSDL MySQL!');
        } else {
          const pinList = obsoleteUsers.map(u => `PIN ${u.pin} (${u.name || 'Không tên'})`).join('\n');
          if (confirm(`Tìm thấy ${obsoleteUsers.length} người dùng trên máy quét không có trong CSDL MySQL:\n\n${pinList}\n\nBạn có muốn XÓA các người dùng này khỏi máy quét để khớp với Database?`)) {
            let deletedCount = 0;
            for (const u of obsoleteUsers) {
              const delRes = await API.delete(`/users/${u.pin}`);
              if (delRes.ok) deletedCount++;
            }
            showToast(`🎉 Đã xóa dọn dẹp thành công ${deletedCount} người dùng thừa trên máy quét ZKTeco!`);
            fetchDeviceInfo();
          }
        }
      } else {
        showToast('Không lấy được danh sách từ máy quét ZKTeco!', 'error');
      }
    } catch (err) {
      showToast(`Lỗi dọn dẹp: ${err.message}`, 'error');
    } finally {
      setIsSyncing(false);
    }
  };

  // Assign Face Photo to Selected User
  const handleAssignFace = async () => {
    if (!selectedUserId) {
      showToast('Vui lòng chọn người dùng cần gán ảnh khuôn mặt!', 'warning');
      return;
    }
    if (!capturedPhoto) {
      showToast('Vui lòng chọn/chụp ảnh khuôn mặt trước!', 'warning');
      return;
    }

    const res = await API.post('/students/face', {
      pin: selectedUserId,
      facePhoto: capturedPhoto
    });

    if (res.ok && res.data.success) {
      showToast(`🎉 Đã gán thành công ảnh khuôn mặt cho User PIN ${selectedUserId}!`);
      loadInitialUsers();
    } else {
      showToast(`Lỗi gán ảnh: ${res.data?.message || 'Không thể lưu'}`, 'error');
    }
  };

  const handlePhotoUpload = (e) => {
    const file = e.target.files[0];
    if (!file) return;
    const reader = new FileReader();
    reader.onload = function (evt) {
      setCapturedPhoto(evt.target.result);
      setSelectedFileName(file.name);
      showToast(`Đã chọn ảnh: ${file.name}`);
    };
    reader.readAsDataURL(file);
  };

  const handleBatchPhotoUpload = async (e) => {
    const files = Array.from(e.target.files);
    if (files.length === 0) return;

    setIsBatchUploading(true);
    showToast(`⏳ Đang xử lý ${files.length} ảnh...`);

    try {
      const requests = [];
      for (let file of files) {
        // Lấy tên file bỏ đuôi (vd: 1001.jpg -> 1001) làm PIN
        const pin = file.name.substring(0, file.name.lastIndexOf('.')) || file.name;

        const base64 = await new Promise((resolve, reject) => {
          const reader = new FileReader();
          reader.onload = () => resolve(reader.result);
          reader.onerror = reject;
          reader.readAsDataURL(file);
        });

        requests.push({ pin, facePhoto: base64 });
      }

      const res = await API.post('/students/batch-face', requests);

      if (res.ok && res.data.success) {
        showToast(`🎉 Upload hàng loạt thành công: ${res.data.successCount} ảnh, lỗi: ${res.data.failCount}`);
        loadInitialUsers();
      } else {
        showToast(`❌ Lỗi upload hàng loạt: ${res.data?.message || 'Không xác định'}`, 'error');
      }
    } catch (err) {
      showToast(`❌ Lỗi xử lý ảnh: ${err.message}`, 'error');
    } finally {
      setIsBatchUploading(false);
      if (batchFileInputRef.current) {
        batchFileInputRef.current.value = '';
      }
    }
  };

  // Load Sync History Modal Data
  const handleOpenSyncHistory = async () => {
    setIsSyncHistoryOpen(true);
    const data = await DB.loadSyncHistory();
    setSyncHistoryData(data);
  };

  // Fetch Attendance Logs from MySQL
  const fetchLogs = async (overrideDate) => {
    const targetDate = typeof overrideDate === 'string' ? overrideDate : logDateFilter;
    const query = targetDate ? `date=${targetDate}` : 'date=all';
    const res = await API.get(`/logs?${query}`);
    if (res.ok && res.data.success) {
      const sorted = res.data.data.sort((a, b) => new Date(b.timestamp) - new Date(a.timestamp));
      setAttendanceLogs(sorted);
      setLogsPage(1);
      showToast(`Đã tải ${sorted.length} bản ghi chấm công`, 'success');
    } else {
      showToast(`Lỗi tải dữ liệu: ${res.data?.message || ''}`, 'error');
    }
  };

  // Export Attendance Logs to Excel (tự động tải từ MySQL nếu chưa có sẵn trong RAM)
  const handleExportLogsExcel = async () => {
    let exportData = attendanceLogs;
    if (logDateFilter) {
      exportData = attendanceLogs.filter(log => {
        const logDate = new Date(log.timestamp);
        const logDateString = logDate.getFullYear() + '-' + String(logDate.getMonth() + 1).padStart(2, '0') + '-' + String(logDate.getDate()).padStart(2, '0');
        return logDateString === logDateFilter;
      });
    }

    // Nếu bảng hiện tại chưa có dữ liệu (chưa bấm Tải hoặc mới chọn ngày khác), tự gọi API MySQL lấy luôn
    if (exportData.length === 0) {
      const todayStr = (() => {
        const d = new Date();
        return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
      })();
      const fetchDate = logDateFilter || todayStr;
      const res = await API.get(`/logs?date=${encodeURIComponent(fetchDate)}`);
      if (res.ok && res.data?.success && Array.isArray(res.data.data)) {
        exportData = res.data.data.sort((a, b) => new Date(b.timestamp) - new Date(a.timestamp));
        setAttendanceLogs(exportData);
      }
    }

    if (activeShift === 'morning') {
      exportData = exportData.filter(log => {
        const d = new Date(log.timestamp);
        const minutes = d.getHours() * 60 + d.getMinutes();
        return minutes <= 11 * 60; // <= 11:00
      });
    } else if (activeShift === 'afternoon') {
      exportData = exportData.filter(log => {
        const d = new Date(log.timestamp);
        const minutes = d.getHours() * 60 + d.getMinutes();
        return minutes >= 11 * 60 + 45; // >= 11:45
      });
    }

    if (exportData.length === 0) {
      showToast('Không có dữ liệu điểm danh để xuất Excel!', 'warning');
      return;
    }

    const userMap = new Map();
    for (const e of employees) userMap.set(e.pin, e);
    for (const u of users) userMap.set(u.pin, u);

    // Map format
    const formattedData = exportData.map(log => {
      const user = userMap.get(log.pin);
      const d = new Date(log.timestamp);
      return {
        'Mã PIN': log.pin,
        'MSSV': user ? (user.mssv || '—') : '',
        'Họ Tên': user ? user.name : 'Không xác định',
        'Lớp / Bộ phận': user ? (user.className || user.department || '') : '',
        'Ngày sinh': user ? (user.dob || '') : '',
        'Ngày': d.toLocaleDateString('vi-VN'),
        'Giờ': d.toLocaleTimeString('vi-VN'),
        'Phương thức': log.verifyModeLabel || 'Khuôn mặt',
        'Trạng thái': log.inOutLabel || 'Vào/Ra'
      };
    });

    const ws = XLSX.utils.json_to_sheet(formattedData);

    // Column widths
    ws['!cols'] = [
      { wch: 15 }, // PIN
      { wch: 16 }, // MSSV
      { wch: 25 }, // Name
      { wch: 18 }, // Lớp
      { wch: 15 }, // Ngày sinh
      { wch: 15 }, // Date
      { wch: 15 }, // Time
      { wch: 20 }, // Method
      { wch: 15 }  // Status
    ];

    const wb = XLSX.utils.book_new();
    XLSX.utils.book_append_sheet(wb, ws, 'DiemDanh');
    let fileDate = '';
    if (logDateFilter) {
      const [yy, mm, dd] = logDateFilter.split('-');
      fileDate = `_${dd}-${mm}-${yy}`;
    }
    const shiftSuffix = activeShift === 'morning' ? '_CaSang' : activeShift === 'afternoon' ? '_CaChieu' : '';
    const fileName = `Nhat_Ky_Diem_Danh${fileDate}${shiftSuffix}.xlsx`;
    XLSX.writeFile(wb, fileName);
    showToast(`Đã xuất file Excel điểm danh (${exportData.length.toLocaleString('vi-VN')} bản ghi)!`);
  };

  // Export Monthly Attendance Logs directly from MySQL
  const handleExportMonthlyLogsExcel = async () => {
    if (!logMonthExport) {
      showToast('Vui lòng chọn tháng cần xuất!', 'warning');
      return;
    }
    const [expYear, expMonth] = logMonthExport.split('-');
    const displayMonth = `${expMonth}/${expYear}`;
    const fileMonth = `${expMonth}-${expYear}`;
    setIsExportingMonth(true);
    try {
      showToast(`⏳ Đang tải lịch sử điểm danh tháng ${displayMonth}...`);
      const res = await API.get(`/logs?month=${encodeURIComponent(logMonthExport)}`);
      if (!res.ok || !res.data?.success) {
        showToast(`❌ Lỗi tải dữ liệu tháng ${displayMonth}: ${res.data?.message || ''}`, 'error');
        return;
      }

      let exportData = res.data.data || [];
      if (activeShift === 'morning') {
        exportData = exportData.filter(log => {
          const d = new Date(log.timestamp);
          return d.getHours() * 60 + d.getMinutes() <= 11 * 60;
        });
      } else if (activeShift === 'afternoon') {
        exportData = exportData.filter(log => {
          const d = new Date(log.timestamp);
          return d.getHours() * 60 + d.getMinutes() >= 11 * 60 + 45;
        });
      }

      if (exportData.length === 0) {
        showToast(`Không có dữ liệu điểm danh nào trong tháng ${displayMonth}!`, 'warning');
        return;
      }

      // Tạo Map tra cứu O(1) để xuất hàng chục nghìn dòng không bị đơ trình duyệt
      const userMap = new Map();
      for (const e of employees) userMap.set(e.pin, e);
      for (const u of users) userMap.set(u.pin, u);

      const formattedData = exportData.map(log => {
        const user = userMap.get(log.pin);
        const d = new Date(log.timestamp);
        return {
          'Mã PIN': log.pin,
          'MSSV': user ? (user.mssv || '—') : '',
          'Họ Tên': user ? user.name : 'Không xác định',
          'Lớp / Bộ phận': user ? (user.className || user.department || '') : '',
          'Ngày sinh': user ? (user.dob || '') : '',
          'Ngày': d.toLocaleDateString('vi-VN'),
          'Giờ': d.toLocaleTimeString('vi-VN'),
          'Phương thức': log.verifyModeLabel || 'Khuôn mặt',
          'Trạng thái': log.inOutLabel || 'Vào/Ra'
        };
      });

      const ws = XLSX.utils.json_to_sheet(formattedData);
      ws['!cols'] = [
        { wch: 15 }, { wch: 16 }, { wch: 25 }, { wch: 18 },
        { wch: 15 }, { wch: 15 }, { wch: 15 }, { wch: 20 }, { wch: 15 }
      ];
      const wb = XLSX.utils.book_new();
      XLSX.utils.book_append_sheet(wb, ws, `Thang_${fileMonth}`);
      const shiftSuffix = activeShift === 'morning' ? '_CaSang' : activeShift === 'afternoon' ? '_CaChieu' : '';
      XLSX.writeFile(wb, `Nhat_Ky_Diem_Danh_Thang_${fileMonth}${shiftSuffix}.xlsx`);
      showToast(`🎉 Đã xuất thành công ${exportData.length.toLocaleString('vi-VN')} bản ghi tháng ${displayMonth}!`);
    } catch (err) {
      showToast(`❌ Lỗi xuất Excel tháng: ${err.message}`, 'error');
    } finally {
      setIsExportingMonth(false);
    }
  };

  // Export Users list to Excel
  const handleExportUsersExcel = () => {
    const exportList = filteredUsers.length > 0 ? filteredUsers : users;
    if (exportList.length === 0) {
      showToast('Không có người dùng nào để xuất!', 'warning');
      return;
    }

    const formattedData = exportList.map((u, i) => ({
      'STT': i + 1,
      'Mã PIN': u.pin || '',
      'Họ và Tên': u.name || '',
      'MSSV': u.mssv || '',
      'Lớp': u.className || '',
      'Ngày Sinh': u.dob || '',
      'Ngành': u.major || '',
      'Chức vụ': u.privilege >= 3 ? 'Quản trị viên' : 'Học sinh',
      'Khuôn mặt': u.hasFace ? 'Đã có' : 'Chưa có',
      'Trạng thái Sync': u.syncStatusCode === 1 ? 'Thành công' : u.syncStatusCode === 2 ? 'Thất bại' : 'Chờ đồng bộ',
    }));

    const ws = XLSX.utils.json_to_sheet(formattedData);
    ws['!cols'] = [
      { wch: 6 },  // STT
      { wch: 14 }, // PIN
      { wch: 28 }, // Họ Tên
      { wch: 15 }, // MSSV
      { wch: 18 }, // Lớp
      { wch: 15 }, // Ngày Sinh
      { wch: 20 }, // Ngành
      { wch: 16 }, // Chức vụ
      { wch: 15 }, // Khuôn mặt
      { wch: 18 }, // Sync
    ];

    const wb = XLSX.utils.book_new();
    XLSX.utils.book_append_sheet(wb, ws, 'DanhSachUser');
    const today = new Date().toISOString().slice(0, 10);
    XLSX.writeFile(wb, `Danh_Sach_Nguoi_Dung_${today}.xlsx`);
    showToast(`Đã xuất ${exportList.length} người dùng ra file Excel thành công!`);
  };


  return (
    <div style={{ display: 'flex', minHeight: '100vh', width: '100vw' }}>
      {/* SIDEBAR */}
      <Sidebar
        currentView={currentView}
        setCurrentView={(v) => { setCurrentView(v); setIsSidebarOpen(false); }}
        deviceConnected={deviceStatus.connected}
        userSession={userSession}
        onLogout={handleLogout}
        isOpen={isSidebarOpen}
        onClose={() => setIsSidebarOpen(false)}
      />

      {/* MAIN CONTENT AREA */}
      <div className="main-content">
        <Topbar
          title={
            currentView === 'dashboard' ? 'Tổng quan Hệ thống' :
              currentView === 'employees' ? 'Quản lý Cán bộ / Giảng viên' :
                currentView === 'users' ? 'Quản lý Sinh viên (App)' :
                  currentView === 'capture' ? 'Khuôn mặt' :
                    currentView === 'device' ? 'Cấu hình Thiết bị ZKTeco' :
                      currentView === 'sync' ? 'Đồng bộ Dữ liệu' : 'Nhật ký Điểm danh'
          }
          userSession={userSession}
          onToggleSidebar={() => setIsSidebarOpen(!isSidebarOpen)}
        />

        <div className="view-container">
          {/* VIEW: EMPLOYEES */}
          {currentView === 'employees' && (
            <EmployeesView showToast={showToast} />
          )}

          {/* VIEW: DASHBOARD */}
          {currentView === 'dashboard' && (
            <div>
              <div className="stats-grid">
                <div className="stat-card">
                  <div className="stat-icon users"><Users /></div>
                  <div className="stat-info">
                    <div className="stat-value">{users.length}</div>
                    <div className="stat-label">Tổng người dùng</div>
                  </div>
                </div>
                <div className="stat-card">
                  <div className="stat-icon faces"><Camera /></div>
                  <div className="stat-info">
                    <div className="stat-value">{users.filter(u => u.hasFace).length}</div>
                    <div className="stat-label">Đã có ảnh khuôn mặt</div>
                  </div>
                </div>
                <div className="stat-card">
                  <div className="stat-icon device"><Cpu /></div>
                  <div className="stat-info">
                    <div className="stat-value" style={{ fontSize: 18, color: deviceStatus.connected ? 'var(--green)' : 'var(--red)' }}>
                      {deviceStatus.connected ? 'Online' : 'Offline'}
                    </div>
                    <div className="stat-label">
                      {deviceStatus.connected ? (deviceStatus.info?.deviceModel || 'SpeedFace-V5L') : 'ZKTeco Hardware'}
                    </div>
                  </div>
                </div>
                <div className="stat-card">
                  <div className="stat-icon sync"><RefreshCw /></div>
                  <div className="stat-info">
                    <div className="stat-value">{users.filter(u => !u.synced || u.syncStatusCode !== 1).length}</div>
                    <div className="stat-label">Chờ đồng bộ xuống máy</div>
                  </div>
                </div>
              </div>

              <div className="section-header">
                <h3 className="section-title">Thao tác nhanh</h3>
              </div>
              <div className="quick-actions">
                <div className="quick-card" onClick={() => setCurrentView('users')}>
                  <div className="quick-icon">📊</div>
                  <div className="quick-label">Import Excel</div>
                  <div className="quick-desc">Xem trước & Gen PIN bỏ đuôi 6</div>
                </div>
                <div className="quick-card" onClick={() => setCurrentView('device')}>
                  <div className="quick-icon">🔌</div>
                  <div className="quick-label">Kết nối Thiết bị</div>
                  <div className="quick-desc">Cấu hình IP máy quét ZKTeco</div>
                </div>
                <div className="quick-card" onClick={() => handleStartSync(false, false)}>
                  <div className="quick-icon">🔄</div>
                  <div className="quick-label">Sync User Mới</div>
                  <div className="quick-desc">Nạp user chưa đồng bộ</div>
                </div>
                <div className="quick-card" onClick={handleOpenSyncHistory}>
                  <div className="quick-icon">📜</div>
                  <div className="quick-label">Lịch sử Sync DB</div>
                  <div className="quick-desc">Tra cứu sync_history</div>
                </div>
              </div>
            </div>
          )}

          {/* VIEW: USERS */}
          {currentView === 'users' && (
            <div>
              <div className="view-header">
                <div>
                  <h1 className="view-title">Quản lý Người dùng ({filteredUsers.length})</h1>
                  <p className="view-subtitle">Quản lý mã PIN, Tên, MSSV và Trạng thái đồng bộ CSDL MySQL</p>
                </div>
                <div className="view-actions">
                  <div className="search-box">
                    <Search style={{ width: 16, height: 16, color: 'var(--text-muted)' }} />
                    <input
                      type="text"
                      placeholder="Tìm kiếm người dùng, PIN, MSSV..."
                      value={searchQuery}
                      onChange={(e) => setSearchQuery(e.target.value)}
                    />
                  </div>

                  <select
                    className="btn btn-secondary"
                    value={classFilter}
                    onChange={(e) => { setClassFilter(e.target.value); setCurrentPage(1); }}
                    style={{ backgroundColor: 'white' }}
                  >
                    <option value="all">Tất cả lớp</option>
                    {Array.from(new Set(users.map(u => u.className).filter(c => c && c.trim() !== ''))).sort().map(c => (
                      <option key={c} value={c}>{c}</option>
                    ))}
                  </select>

                  <select
                    className="btn btn-secondary"
                    value={sortOrder}
                    onChange={(e) => { setSortOrder(e.target.value); setCurrentPage(1); }}
                    style={{ backgroundColor: 'white' }}
                  >
                    <option value="default">Sắp xếp</option>
                    <option value="asc">Tên A-Z</option>
                    <option value="desc">Tên Z-A</option>
                    <option value="pin_asc">Mã PIN tăng dần</option>
                    <option value="pin_desc">Mã PIN giảm dần</option>
                  </select>

                  <button className="btn btn-secondary" onClick={handleExportUsersExcel}>
                    <Download style={{ width: 16, height: 16 }} />
                    Xuất Excel
                  </button>

                  <label className="btn btn-secondary" style={{ cursor: 'pointer' }}>
                    <FileSpreadsheet style={{ width: 16, height: 16 }} />
                    Nhập Excel
                    <input type="file" accept=".xlsx, .xls" hidden onChange={(e) => { setExcelActionType('import'); handleExcelFileUpload(e); }} />
                  </label>

                  <label className="btn btn-secondary" style={{ cursor: 'pointer' }}>
                    <Edit style={{ width: 16, height: 16 }} />
                    Sửa hàng loạt
                    <input type="file" accept=".xlsx, .xls" hidden onChange={(e) => { setExcelActionType('update'); handleExcelFileUpload(e); }} />
                  </label>

                  {/* Nút Đồng bộ máy quét tích hợp trực tiếp trong trang Sinh viên */}
                  <button 
                    className="btn btn-secondary" 
                    onClick={() => handleStartSync(false, false)}
                    disabled={isSyncing}
                    style={{ 
                      borderColor: 'var(--primary)', 
                      color: 'var(--primary)', 
                      fontWeight: 700,
                      backgroundColor: '#ffffff'
                    }}
                    title="Nạp sinh viên mới/chưa đồng bộ xuống các máy quét ZKTeco"
                  >
                    <RefreshCw style={{ width: 16, height: 16 }} className={isSyncing ? 'spin' : ''} />
                    {isSyncing ? `Đang đồng bộ (${syncProgress}%)...` : 'Đồng bộ SV mới'}
                    {!isSyncing && users.filter(u => !u.synced || u.syncStatusCode !== 1).length > 0 && (
                      <span style={{
                        backgroundColor: 'var(--primary)',
                        color: '#ffffff',
                        borderRadius: 10,
                        padding: '1px 7px',
                        fontSize: 11,
                        marginLeft: 4,
                        fontWeight: 700
                      }}>
                        {users.filter(u => !u.synced || u.syncStatusCode !== 1).length}
                      </span>
                    )}
                  </button>

                  <button 
                    className="btn btn-secondary" 
                    onClick={() => {
                      if (window.confirm(`Bạn có chắc muốn nạp TOÀN BỘ ${users.length} sinh viên xuống tất cả các máy quét (dành cho máy mới)?`)) {
                        handleStartSync(false, true);
                      }
                    }}
                    disabled={isSyncing}
                    style={{ 
                      borderColor: '#10b981', 
                      color: '#059669', 
                      fontWeight: 700,
                      backgroundColor: '#ffffff'
                    }}
                    title="Nạp toàn bộ sinh viên trong CSDL xuống tất cả các máy (khuyên dùng khi mới gắn máy mới)"
                  >
                    <RefreshCw style={{ width: 16, height: 16 }} className={isSyncing ? 'spin' : ''} />
                    Nạp tất cả SV (Máy mới)
                  </button>

                  <button className="btn btn-primary" onClick={handleOpenAddUserModal}>
                    <Plus style={{ width: 16, height: 16 }} /> Thêm thủ công
                  </button>
                </div>
              </div>

              {/* Progress bar khi đang đồng bộ */}
              {isSyncing && (
                <div style={{
                  background: '#eff6ff',
                  border: '1px solid #bfdbfe',
                  borderRadius: 10,
                  padding: '12px 16px',
                  marginBottom: 16
                }}>
                  <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: 13, fontWeight: 600, color: '#1e40af', marginBottom: 6 }}>
                    <span>Đang tiến hành đẩy danh sách sinh viên xuống máy quét ZKTeco...</span>
                    <span>{syncProgress}%</span>
                  </div>
                  <div style={{ height: 6, background: '#dbeafe', borderRadius: 3, overflow: 'hidden' }}>
                    <div style={{ height: '100%', width: `${syncProgress}%`, background: 'var(--primary)', transition: 'width 0.3s' }} />
                  </div>
                </div>
              )}

              {/* Filter Tabs */}
              <div style={{ display: 'flex', gap: 8, marginBottom: 16 }}>
                {[
                  { id: 'all', label: 'Tất cả' },
                  { id: 'unsynced', label: 'Chưa đồng bộ' },
                  { id: 'failed', label: 'Sync thất bại' },
                  { id: 'face', label: 'Đã có khuôn mặt' },
                  { id: 'no_face', label: 'Chưa có khuôn mặt' },
                  { id: 'admin', label: 'Quản trị viên' }
                ].map(f => (
                  <button
                    key={f.id}
                    className={`filter-btn ${userFilter === f.id ? 'active' : ''}`}
                    onClick={() => { setUserFilter(f.id); setCurrentPage(1); }}
                  >
                    {f.label}
                  </button>
                ))}
              </div>

              {/* Users Table */}
              <div className="user-table-wrapper">
                <table className="user-table">
                  <thead>
                    <tr>
                      <th style={{ width: 60, textAlign: 'center' }}>STT</th>
                      <th>Mã PIN (ID)</th>
                      <th>Họ và Tên</th>
                      <th>MSSV</th>
                      <th>Lớp</th>
                      <th>Chức vụ</th>
                      <th>Khuôn mặt</th>
                      <th>Trạng thái Sync</th>
                      <th style={{ textAlign: 'right' }}>Thao tác</th>
                    </tr>
                  </thead>
                  <tbody>
                    {paginatedUsers.length === 0 ? (
                      <tr><td colSpan="8" style={{ textAlign: 'center', padding: 40, color: 'var(--text-muted)' }}>Không tìm thấy người dùng nào</td></tr>
                    ) : (
                      paginatedUsers.map((u, i) => {
                        const actualIndex = (currentPage - 1) * rowsPerPage + i + 1;
                        return (
                          <tr key={u.pin || i}>
                            <td style={{ textAlign: 'center', color: 'var(--text-muted)' }}>{actualIndex}</td>
                            <td><code style={{ fontWeight: 700, color: 'var(--primary)' }}>{u.pin}</code></td>
                            <td><b>{u.name}</b></td>
                            <td>{u.mssv || '-'}</td>
                            <td>{u.className || '-'}</td>
                            <td>
                              {u.privilege >= 3 ? (
                                <span className="badge badge-admin">Admin ({u.privilege})</span>
                              ) : (
                                <span className="badge badge-user">Học Sinh</span>
                              )}
                            </td>
                            <td>
                              {u.hasFace ? (
                                <span className="badge badge-has-face">Đã có</span>
                              ) : (
                                <span className="badge badge-no-face" style={{ backgroundColor: '#fff0f0', color: '#ff4d4f' }}>Chưa có</span>
                              )}
                            </td>
                            <td>
                              {u.syncStatusCode === 1 ? (
                                <span className="badge badge-has-face">Success</span>
                              ) : u.syncStatusCode === 2 ? (
                                <span className="badge badge-no-face">Failed</span>
                              ) : (
                                <span className="badge badge-pending">Pending</span>
                              )}
                            </td>
                            <td style={{ textAlign: 'right' }}>
                              <button
                                className="btn btn-ghost btn-sm"
                                style={{ marginRight: 6 }}
                                onClick={() => { setEditingUser(u); setIsUserModalOpen(true); }}
                              >
                                <Edit style={{ width: 14, height: 14 }} />
                              </button>
                              <button
                                className="btn btn-danger btn-sm"
                                onClick={() => handleDeleteUser(u.pin)}
                              >
                                <Trash2 style={{ width: 14, height: 14 }} />
                              </button>
                            </td>
                          </tr>
                        );
                      })
                    )}
                  </tbody>
                </table>
              </div>

              {/* Pagination Controls */}
              {totalPages > 1 && (
                <div style={{ display: 'flex', justifyContent: 'center', alignItems: 'center', marginTop: 16, gap: 16, marginBottom: 24 }}>
                  <button
                    className="btn btn-secondary"
                    onClick={() => setCurrentPage(p => Math.max(1, p - 1))}
                    disabled={currentPage === 1}
                  >
                    Trang trước
                  </button>
                  <span style={{ fontSize: 14, fontWeight: 500 }}>
                    Trang {currentPage} / {totalPages} (Tổng: {filteredUsers.length})
                  </span>
                  <button
                    className="btn btn-secondary"
                    onClick={() => setCurrentPage(p => Math.min(totalPages, p + 1))}
                    disabled={currentPage === totalPages}
                  >
                    Trang sau
                  </button>
                </div>
              )}
            </div>
          )}

          {/* VIEW: DEVICE CONNECTION & HARDWARE CONFIG */}
          {currentView === 'device' && (
            <div>
              <div className="view-header">
                <div>
                  <h1 className="view-title">Cấu hình & Kết nối Thiết bị ZKTeco</h1>
                  <p className="view-subtitle">Thiết lập IP, Port và kiểm tra thông tin phần cứng máy quét nhận dạng khuôn mặt</p>
                </div>
              </div>

              <div className="responsive-grid">
                {/* Form kết nối */}
                <div style={{ background: 'var(--bg-card)', border: '1px solid var(--border)', borderRadius: 'var(--radius-lg)', padding: 24 }}>
                  <h3 style={{ fontSize: 18, fontWeight: 700, marginBottom: 18, display: 'flex', alignItems: 'center', gap: 8 }}>
                    <Wifi style={{ width: 20, height: 20, color: 'var(--primary)' }} />
                    Thông số Kết nối Mạng
                  </h3>

                  <div className="form-group">
                    <label className="form-label">Phương thức kết nối</label>
                    <select
                      className="form-input"
                      value={deviceConfig.connType}
                      onChange={(e) => setDeviceConfig({ ...deviceConfig, connType: e.target.value })}
                    >
                      <option value="tcp">TCP/IP Ethernet (Mạng LAN / IP Server)</option>
                      <option value="rs">RS485 / Cổng Serial</option>
                      <option value="usb">Cổng USB</option>
                    </select>
                  </div>

                  <div style={{ display: 'grid', gridTemplateColumns: '2fr 1fr', gap: 12 }}>
                    <div className="form-group">
                      <label className="form-label">Địa chỉ IP Máy quét *</label>
                      <input
                        type="text"
                        className="form-input"
                        value={deviceConfig.ip}
                        onChange={(e) => setDeviceConfig({ ...deviceConfig, ip: e.target.value })}
                        placeholder="192.168.1.201"
                      />
                    </div>
                    <div className="form-group">
                      <label className="form-label">Cổng Port</label>
                      <input
                        type="number"
                        className="form-input"
                        value={deviceConfig.port}
                        onChange={(e) => setDeviceConfig({ ...deviceConfig, port: e.target.value })}
                        placeholder="4370"
                      />
                    </div>
                  </div>

                  <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
                    <div className="form-group">
                      <label className="form-label">Mã CommKey</label>
                      <input
                        type="number"
                        className="form-input"
                        value={deviceConfig.commKey}
                        onChange={(e) => setDeviceConfig({ ...deviceConfig, commKey: e.target.value })}
                        placeholder="0"
                      />
                    </div>
                    <div className="form-group">
                      <label className="form-label">Mã Machine ID</label>
                      <input
                        type="number"
                        className="form-input"
                        value={deviceConfig.machineNumber}
                        onChange={(e) => setDeviceConfig({ ...deviceConfig, machineNumber: e.target.value })}
                        placeholder="1"
                      />
                    </div>
                  </div>

                  <div style={{ display: 'flex', gap: 12, marginTop: 16 }}>
                    <button
                      className="btn btn-primary"
                      onClick={handleConnectDevice}
                      disabled={deviceStatus.loading}
                      style={{ padding: '12px 24px', flex: 1 }}
                    >
                      <Wifi style={{ width: 18, height: 18 }} />
                      {deviceStatus.loading ? 'Đang kiểm tra kết nối...' : '🔌 Kết nối thiết bị'}
                    </button>

                    {deviceStatus.connected && (
                      <button
                        className="btn btn-danger"
                        onClick={handleDisconnectDevice}
                        style={{ padding: '12px 20px' }}
                      >
                        ❌ Ngắt kết nối
                      </button>
                    )}
                  </div>
                </div>

                {/* Bảng trạng thái phần cứng realtime */}
                <div style={{ background: 'var(--bg-card)', border: '1px solid var(--border)', borderRadius: 'var(--radius-lg)', padding: 24, boxShadow: '0 8px 30px rgba(0,0,0,0.04)' }}>
                  <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 20 }}>
                    <div>
                      <h3 style={{ fontSize: 18, fontWeight: 800, letterSpacing: '-0.3px' }}>Danh sách Máy chấm công</h3>
                      <p style={{ fontSize: 13, color: 'var(--text-muted)', marginTop: 4 }}>Quản lý đa thiết bị ZKTeco trực tiếp</p>
                    </div>
                    <span style={{
                      padding: '6px 14px',
                      borderRadius: 20,
                      fontSize: 13,
                      fontWeight: 700,
                      backgroundColor: deviceStatus.connected ? 'rgba(16, 185, 129, 0.1)' : 'rgba(239, 68, 68, 0.1)',
                      color: deviceStatus.connected ? '#10b981' : '#ef4444',
                      border: `1px solid ${deviceStatus.connected ? 'rgba(16, 185, 129, 0.2)' : 'rgba(239, 68, 68, 0.2)'}`,
                      display: 'flex',
                      alignItems: 'center',
                      gap: 6
                    }}>
                      <div style={{ width: 8, height: 8, borderRadius: '50%', backgroundColor: deviceStatus.connected ? '#10b981' : '#ef4444' }}></div>
                      {allDevicesStatus.filter(d => d.connected).length} Máy Online
                    </span>
                  </div>

                  {allDevicesStatus.length > 0 ? (
                    <div style={{ display: 'flex', flexDirection: 'column', gap: 16, marginBottom: 24 }}>
                      {allDevicesStatus.map((device, index) => (
                        <div key={index} style={{
                          border: '1px solid var(--border)',
                          borderLeft: `4px solid ${device.connected ? '#10b981' : '#ef4444'}`,
                          borderRadius: 12,
                          padding: '16px 20px',
                          backgroundColor: 'var(--bg-card)',
                          backgroundImage: device.connected ? 'linear-gradient(to right, rgba(16, 185, 129, 0.03), transparent)' : 'linear-gradient(to right, rgba(239, 68, 68, 0.03), transparent)',
                          boxShadow: '0 2px 10px rgba(0,0,0,0.02)',
                          transition: 'transform 0.2s ease, box-shadow 0.2s ease',
                          cursor: 'default',
                        }}
                          onMouseEnter={(e) => { e.currentTarget.style.transform = 'translateY(-2px)'; e.currentTarget.style.boxShadow = '0 6px 16px rgba(0,0,0,0.06)'; }}
                          onMouseLeave={(e) => { e.currentTarget.style.transform = 'translateY(0)'; e.currentTarget.style.boxShadow = '0 2px 10px rgba(0,0,0,0.02)'; }}
                        >
                          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 14 }}>
                            <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
                              <Server style={{ width: 18, height: 18, color: device.connected ? '#10b981' : '#ef4444' }} />
                              <div style={{ fontWeight: 800, fontSize: 16, letterSpacing: '0.5px' }}>{device.ip}</div>
                            </div>
                            <span style={{
                              fontSize: 12, fontWeight: 700,
                              color: device.connected ? '#10b981' : '#ef4444',
                              textTransform: 'uppercase', letterSpacing: '0.5px'
                            }}>
                              {device.connected ? 'Online' : 'Offline'}
                            </span>
                          </div>

                          {device.connected && device.info ? (
                            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '10px 16px', fontSize: 13, color: 'var(--text-secondary)' }}>
                              <div>Model: <b style={{ color: 'var(--text-primary)' }}>{device.info.deviceModel || 'ZKTeco SpeedFace'}</b></div>
                              <div>Serial: <code style={{ background: 'var(--bg-secondary)', padding: '2px 6px', borderRadius: 4 }}>{device.info.serialNumber}</code></div>
                              <div>Người dùng: <b style={{ color: 'var(--primary)' }}>{device.info.userCount}</b></div>
                              <div>Khuôn mặt: <b style={{ color: 'var(--primary)' }}>{device.info.faceCount}</b></div>
                              <div style={{ gridColumn: '1 / -1' }}>Tổng bản ghi chấm công: <b style={{ color: 'var(--text-primary)' }}>{device.info.logCount}</b></div>
                            </div>
                          ) : (
                            <div style={{ fontSize: 13, color: 'var(--text-muted)', display: 'flex', alignItems: 'center', gap: 6 }}>
                              <WifiOff style={{ width: 14, height: 14 }} /> Không thể kết nối đến máy chấm công.
                            </div>
                          )}
                        </div>
                      ))}
                      <div style={{ display: 'flex', flexDirection: 'column', gap: 10, marginTop: 10 }}>
                        <button 
                          className="btn btn-primary w-full" 
                          onClick={handleCrossSyncFaces}
                          disabled={isSyncing}
                          style={{
                            padding: '11px 16px',
                            fontWeight: 700,
                            fontSize: 13,
                            boxShadow: '0 4px 12px rgba(37, 99, 235, 0.25)'
                          }}
                        >
                          <RefreshCw style={{ width: 16, height: 16 }} className={isSyncing ? 'spin' : ''} />
                          {isSyncing ? 'Đang đồng bộ chéo khuôn mặt...' : '🔄 Đồng bộ chéo Khuôn mặt giữa TẤT CẢ các máy'}
                        </button>
                        <button className="btn btn-secondary w-full" onClick={handleSyncTime}>
                          <Clock style={{ width: 16, height: 16 }} /> 🕒 Đồng bộ Giờ TẤT CẢ
                        </button>
                        <button className="btn btn-danger w-full" onClick={handleRestartDevice}>
                          <Power style={{ width: 16, height: 16 }} /> ⚡ Khởi động lại TẤT CẢ
                        </button>
                      </div>
                    </div>
                  ) : (
                    <div style={{ textAlign: 'center', padding: '40px 10px', color: 'var(--text-muted)' }}>
                      <Wifi style={{ width: 48, height: 48, strokeWidth: 1, marginBottom: 12 }} />
                      <p>Chưa có máy quét ZKTeco nào được kết nối.</p>
                      <p style={{ fontSize: 12, marginTop: 4 }}>Vui lòng kiểm tra lại cấu hình hoặc thêm máy thủ công.</p>
                    </div>
                  )}
                </div>
              </div>
            </div>
          )}

          {/* VIEW: CAPTURE & ASSIGN FACE PHOTO */}
          {currentView === 'capture' && (
            <div>
              <div className="view-header">
                <div>
                  <h1 className="view-title">Quản lý Ảnh Khuôn Mặt (Face Photo)</h1>
                  <p className="view-subtitle">Chụp trực tiếp từ Webcam hoặc Upload file ảnh để gán cho người dùng</p>
                </div>
              </div>

              <div className="responsive-grid">
                {/* Upload & Preview Area */}
                <div style={{ background: 'var(--bg-card)', border: '1px solid var(--border)', borderRadius: 'var(--radius-lg)', padding: 24, textAlign: 'center' }}>
                  <div style={{ width: 280, height: 280, margin: '0 auto 20px', borderRadius: 20, overflow: 'hidden', border: '2px dashed var(--border)', background: 'var(--bg-elevated)', display: 'flex', alignItems: 'center', justifyCenter: 'center' }}>
                    {capturedPhoto ? (
                      <img src={capturedPhoto} alt="Khuôn mặt" style={{ width: '100%', height: '100%', objectFit: 'cover' }} />
                    ) : (
                      <div style={{ color: 'var(--text-muted)', padding: 20 }}>
                        <Camera style={{ width: 54, height: 54, strokeWidth: 1, marginBottom: 10 }} />
                        <p style={{ fontSize: 13 }}>Chưa chọn/chụp ảnh khuôn mặt</p>
                      </div>
                    )}
                  </div>

                  <div style={{ display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 12 }}>
                    <button className="btn btn-secondary" onClick={() => fileInputRef.current?.click()}>
                      <Upload style={{ width: 16, height: 16 }} /> Upload file ảnh
                      <input type="file" accept="image/*" ref={fileInputRef} hidden onChange={handlePhotoUpload} />
                    </button>
                    {selectedFileName && (
                      <p style={{ fontSize: 13, color: 'var(--text-muted)', maxWidth: 280, whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' }}>
                        <span style={{ fontWeight: 600 }}>File:</span> {selectedFileName}
                      </p>
                    )}
                  </div>
                </div>

                {/* Select User & Assign */}
                <div style={{ background: 'var(--bg-card)', border: '1px solid var(--border)', borderRadius: 'var(--radius-lg)', padding: 24 }}>
                  <h3 style={{ fontSize: 16, fontWeight: 700, marginBottom: 16 }}>Gán Ảnh cho Người dùng</h3>

                  <div className="form-group">
                    <label className="form-label">Tìm kiếm và Chọn người dùng</label>
                    <input
                      type="text"
                      className="form-input"
                      placeholder="Nhập tên, mã PIN hoặc MSSV để tìm..."
                      value={photoUserSearchQuery}
                      onChange={(e) => setPhotoUserSearchQuery(e.target.value)}
                      style={{ marginBottom: 8 }}
                    />
                    <select
                      className="form-input"
                      value={selectedUserId}
                      onChange={(e) => setSelectedUserId(e.target.value)}
                    >
                      <option value="">-- Chọn User từ danh sách --</option>
                      {users.filter(u => {
                        if (!debouncedPhotoSearch) return true;
                        const q = debouncedPhotoSearch.toLowerCase();
                        return (u.name && u.name.toLowerCase().includes(q)) ||
                          (u.pin && u.pin.includes(q)) ||
                          (u.mssv && u.mssv.includes(q));
                      }).map(u => (
                        <option key={u.pin} value={u.pin}>
                          {u.pin} - {u.name} {u.hasFace ? ' (Đã có ảnh)' : ''}
                        </option>
                      ))}
                    </select>
                  </div>

                  <button
                    className="btn btn-primary w-full"
                    onClick={handleAssignFace}
                    style={{ marginTop: 20, padding: 12 }}
                  >
                    <UserCheck style={{ width: 18, height: 18 }} /> 💾 Gán ảnh khuôn mặt cho User
                  </button>

                  <div style={{ marginTop: 32, paddingTop: 24, borderTop: '1px solid var(--border)' }}>
                    <h3 style={{ fontSize: 15, fontWeight: 700, marginBottom: 12, color: 'var(--primary)' }}>Tải lên Hàng loạt (Tự động gán)</h3>
                    <p style={{ fontSize: 13, color: 'var(--text-muted)', marginBottom: 16 }}>
                      Tên file ảnh <b>bắt buộc</b> phải là mã PIN (VD: <code>1001.jpg</code>). Hệ thống sẽ tự động đọc tên file và gán cho người dùng tương ứng.
                    </p>
                    <button
                      className="btn btn-secondary w-full"
                      onClick={() => batchFileInputRef.current?.click()}
                      disabled={isBatchUploading}
                    >
                      <Upload style={{ width: 16, height: 16 }} />
                      {isBatchUploading ? 'Đang xử lý...' : 'Chọn nhiều ảnh cùng lúc'}
                      <input
                        type="file"
                        accept="image/*"
                        multiple
                        ref={batchFileInputRef}
                        hidden
                        onChange={handleBatchPhotoUpload}
                      />
                    </button>
                  </div>
                </div>
              </div>
            </div>
          )}

          {/* VIEW: SYNC */}
          {currentView === 'sync' && (
            <div>
              <div className="view-header">
                <div>
                  <h1 className="view-title">Đồng bộ Dữ liệu xuống Máy quét</h1>
                  <p className="view-subtitle">Đẩy danh sách người dùng & ảnh khuôn mặt xuống thiết bị ZKTeco</p>
                </div>
                <div className="view-actions">
                  <button className="btn btn-secondary" onClick={handleOpenSyncHistory}>
                    <History style={{ width: 16, height: 16 }} /> Lịch sử Sync DB
                  </button>
                </div>
              </div>

              <div className="sync-grid-layout" style={{ display: 'grid', gridTemplateColumns: '1fr 340px', gap: 20 }}>
                <div style={{ background: 'var(--bg-card)', border: '1px solid var(--border)', borderRadius: 'var(--radius-lg)', padding: 24 }}>
                  <h3 style={{ fontSize: 18, fontWeight: 700, marginBottom: 16 }}>Tùy chọn Đồng bộ linh hoạt</h3>

                  <div style={{ display: 'flex', gap: 12, flexWrap: 'wrap', marginBottom: 24 }}>
                    <button
                      className="btn btn-primary"
                      onClick={() => handleStartSync(false, false)}
                      disabled={isSyncing}
                      style={{ padding: '12px 24px', fontSize: 15 }}
                    >
                      <Play style={{ width: 18, height: 18 }} /> Bắt đầu đồng bộ User mới
                    </button>

                    <button
                      className="btn btn-secondary"
                      onClick={() => handleStartSync(false, true)}
                      disabled={isSyncing}
                      style={{ padding: '12px 20px' }}
                    >
                      <RefreshCw style={{ width: 16, height: 16 }} /> 🔄 Sync tất cả
                    </button>

                    <button
                      className="btn btn-ghost"
                      onClick={() => handleStartSync(true, false)}
                      disabled={isSyncing}
                      style={{ padding: '12px 20px', color: 'var(--orange)' }}
                    >
                      <AlertTriangle style={{ width: 16, height: 16 }} /> ⚠️ Sync user lỗi
                    </button>

                    <button
                      className="btn btn-danger"
                      onClick={handleCleanDeviceUsers}
                      disabled={isSyncing}
                      style={{ padding: '12px 20px' }}
                    >
                      <Trash2 style={{ width: 16, height: 16 }} /> 🧹 Dọn dẹp user thừa trên máy
                    </button>
                  </div>

                  {isSyncing && (
                    <div style={{ marginBottom: 20 }}>
                      <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: 13, marginBottom: 6 }}>
                        <span>Đang tiến hành đẩy dữ liệu xuống ZKTeco...</span>
                        <span>{syncProgress}%</span>
                      </div>
                      <div style={{ height: 8, background: 'var(--bg-elevated)', borderRadius: 4, overflow: 'hidden' }}>
                        <div style={{ height: '100%', width: `${syncProgress}%`, background: 'var(--primary)', transition: 'width 0.3s' }} />
                      </div>
                    </div>
                  )}
                </div>

                <div style={{ background: 'var(--bg-card)', border: '1px solid var(--border)', borderRadius: 'var(--radius-lg)', padding: 20 }}>
                  <h4 style={{ fontSize: 15, fontWeight: 600, marginBottom: 12 }}>Thông tin Thiết bị</h4>
                  <div style={{ fontSize: 13, display: 'flex', flexDirection: 'column', gap: 8, color: 'var(--text-secondary)' }}>
                    <div>Model: <b>{deviceStatus.info?.deviceModel || 'ZKTeco SpeedFace-V5L'}</b></div>
                    <div>IP: <b>{deviceConfig.ip}:{deviceConfig.port}</b></div>
                    <div>Serial: <code>{deviceStatus.info?.serialNumber || 'Ngoại tuyến'}</code></div>
                    <div>Trạng thái: <span className={`badge ${deviceStatus.connected ? 'badge-online' : 'badge-offline'}`}>
                      {deviceStatus.connected ? 'Đã kết nối' : 'Chưa kết nối'}
                    </span></div>
                  </div>
                </div>
              </div>
            </div>
          )}

          {/* VIEW: LOGS */}
          {currentView === 'logs' && (() => {
            let filteredLogs = attendanceLogs;
            if (logDateFilter) {
              filteredLogs = attendanceLogs.filter(log => {
                const logDate = new Date(log.timestamp);
                const logDateString = logDate.getFullYear() + '-' + String(logDate.getMonth() + 1).padStart(2, '0') + '-' + String(logDate.getDate()).padStart(2, '0');
                return logDateString === logDateFilter;
              });
            }

            if (activeShift === 'morning') {
              filteredLogs = filteredLogs.filter(log => {
                const d = new Date(log.timestamp);
                const minutes = d.getHours() * 60 + d.getMinutes();
                return minutes <= 11 * 60; // <= 11:00
              });
            } else if (activeShift === 'afternoon') {
              filteredLogs = filteredLogs.filter(log => {
                const d = new Date(log.timestamp);
                const minutes = d.getHours() * 60 + d.getMinutes();
                return minutes >= 11 * 60 + 45; // >= 11:45
              });
            }

            const totalLogs = filteredLogs.length;
            const totalPages = Math.ceil(totalLogs / logsPageSize) || 1;
            const paginatedLogs = filteredLogs.slice((logsPage - 1) * logsPageSize, logsPage * logsPageSize);

            return (
              <div>
                <div className="view-header" style={{ flexWrap: 'wrap', gap: 12 }}>
                  <div>
                    <h1 className="view-title">Nhật ký Chấm công & Điểm danh</h1>
                    <p className="view-subtitle">Bản ghi quét khuôn mặt/thẻ từ máy quét ZKTeco</p>
                  </div>
                  <div className="view-actions" style={{ display: 'flex', gap: 8, flexWrap: 'wrap', alignItems: 'center' }}>
                    <div style={{ display: 'flex', alignItems: 'center', gap: 6, background: 'var(--bg-elevated)', padding: '6px 10px', borderRadius: 'var(--radius-md)', border: '1px solid var(--border)' }}>
                      <span style={{ fontSize: 13, color: 'var(--text-secondary)', whiteSpace: 'nowrap' }}>Lọc ngày:</span>
                      <input
                        type="date"
                        value={logDateFilter}
                        onChange={(e) => { const val = e.target.value; setLogDateFilter(val); setLogsPage(1); fetchLogs(val); }}
                        style={{ border: 'none', background: 'transparent', outline: 'none', fontFamily: 'inherit', color: 'var(--text-primary)' }}
                      />
                      <button
                        onClick={() => { if (logDateFilter) { setLogDateFilter(''); setLogsPage(1); fetchLogs(''); } }}
                        title="Xóa lọc ngày"
                        style={{ color: 'var(--red)', fontSize: 18, lineHeight: 1, width: 16, visibility: logDateFilter ? 'visible' : 'hidden', cursor: logDateFilter ? 'pointer' : 'default' }}
                      >&times;</button>
                    </div>
                    <button className="btn btn-primary" onClick={handleExportLogsExcel} style={{ whiteSpace: 'nowrap' }}>
                      <Download style={{ width: 16, height: 16 }} /> Xuất Excel Ngày
                    </button>
                    <div style={{ display: 'flex', alignItems: 'center', gap: 4, background: 'var(--bg-elevated)', padding: '6px 10px', borderRadius: 'var(--radius-md)', border: '1px solid var(--border)' }}>
                      <select
                        value={(logMonthExport || '2026-12').split('-')[1]}
                        onChange={(e) => {
                          const y = (logMonthExport || '2026-12').split('-')[0];
                          setLogMonthExport(`${y}-${e.target.value}`);
                        }}
                        style={{ border: 'none', background: 'transparent', outline: 'none', fontFamily: 'inherit', color: 'var(--text-primary)', fontWeight: 500, cursor: 'pointer' }}
                      >
                        {Array.from({ length: 12 }, (_, idx) => {
                          const mm = String(idx + 1).padStart(2, '0');
                          return <option key={mm} value={mm} style={{ background: 'var(--bg-card)', color: 'var(--text-primary)' }}>Tháng {idx + 1}</option>;
                        })}
                      </select>
                      <span style={{ color: 'var(--text-muted)' }}>/</span>
                      <select
                        value={(logMonthExport || '2026-12').split('-')[0]}
                        onChange={(e) => {
                          const m = (logMonthExport || '2026-12').split('-')[1];
                          setLogMonthExport(`${e.target.value}-${m}`);
                        }}
                        style={{ border: 'none', background: 'transparent', outline: 'none', fontFamily: 'inherit', color: 'var(--text-primary)', fontWeight: 500, cursor: 'pointer' }}
                      >
                        {[2025, 2026, 2027, 2028].map(y => (
                          <option key={y} value={String(y)} style={{ background: 'var(--bg-card)', color: 'var(--text-primary)' }}>Năm {y}</option>
                        ))}
                      </select>
                    </div>
                    <button
                      className="btn btn-primary"
                      onClick={handleExportMonthlyLogsExcel}
                      disabled={isExportingMonth}
                      style={{ background: 'linear-gradient(135deg, #059669, #10b981)', whiteSpace: 'nowrap' }}
                    >
                      <Download style={{ width: 16, height: 16 }} />
                      {isExportingMonth ? 'Đang xuất tháng...' : 'Xuất Excel Tháng'}
                    </button>
                  </div>
                </div>

                {/* Filter Tabs for Shifts */}
                <div style={{ display: 'flex', gap: 8, marginBottom: 16 }}>
                  {[
                    { id: 'all', label: 'Tất cả các ca' },
                    { id: 'morning', label: 'Ca Sáng (Đến 11h00)' },
                    { id: 'afternoon', label: 'Ca Chiều (Từ 11h45)' }
                  ].map(f => (
                    <button
                      key={f.id}
                      className={`filter-btn ${activeShift === f.id ? 'active' : ''}`}
                      onClick={() => { setActiveShift(f.id); setLogsPage(1); }}
                    >
                      {f.label}
                    </button>
                  ))}
                </div>

                <div className="user-table-wrapper">
                  <table className="user-table">
                    <thead>
                      <tr>
                        <th>Thời gian</th>
                        <th>Mã PIN</th>
                        <th>MSSV</th>
                        <th>Tên người dùng</th>
                        <th>Lớp</th>
                        <th>Ngày sinh</th>
                        <th>Phương thức</th>
                        <th>Trạng thái</th>
                      </tr>
                    </thead>
                    <tbody>
                      {attendanceLogs.length === 0 ? (
                        <tr>
                          <td colSpan="8" style={{ textAlign: 'center', padding: 40, color: 'var(--text-muted)' }}>
                            Chọn ngày ở ô Lọc ngày phía trên để xem dữ liệu điểm danh
                          </td>
                        </tr>
                      ) : filteredLogs.length === 0 ? (
                        <tr>
                          <td colSpan="8" style={{ textAlign: 'center', padding: 40, color: 'var(--text-muted)' }}>
                            Không có dữ liệu trong ngày {logDateFilter}
                          </td>
                        </tr>
                      ) : (
                        paginatedLogs.map((log, idx) => {
                          const user = users.find(u => u.pin === log.pin) || employees.find(e => e.pin === log.pin);
                          const d = new Date(log.timestamp);
                          return (
                            <tr key={idx}>
                              <td>
                                <div style={{ fontWeight: 600 }}>{d.toLocaleTimeString('vi-VN')}</div>
                                <div style={{ fontSize: 12, color: 'var(--text-muted)' }}>{d.toLocaleDateString('vi-VN')}</div>
                              </td>
                              <td style={{ fontWeight: 500 }}>{log.pin}</td>
                              <td style={{ color: user?.mssv ? 'var(--text-primary)' : 'var(--text-muted)' }}>{user?.mssv || '—'}</td>
                              <td>{user ? user.name : <span style={{ color: 'var(--text-muted)' }}>Không xác định</span>}</td>
                              <td style={{ color: user?.className || user?.department ? 'var(--text-primary)' : 'var(--text-muted)' }}>
                                {user?.className || user?.department || '—'}
                              </td>
                              <td style={{ color: user?.dob ? 'var(--text-primary)' : 'var(--text-muted)' }}>{user?.dob || '—'}</td>
                              <td>{log.verifyModeLabel || 'Khuôn mặt/Vân tay'}</td>
                              <td>{log.inOutLabel || 'Vào/Ra'}</td>
                            </tr>
                          );
                        })
                      )}
                    </tbody>
                  </table>
                </div>

                {/* Pagination Controls */}
                {totalLogs > logsPageSize && (
                  <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginTop: 16, padding: '10px 16px', background: 'var(--bg-elevated)', borderRadius: 'var(--radius-md)', border: '1px solid var(--border)' }}>
                    <div style={{ fontSize: 13, color: 'var(--text-secondary)' }}>
                      Hiển thị {((logsPage - 1) * logsPageSize) + 1} - {Math.min(logsPage * logsPageSize, totalLogs)} trên tổng số <strong style={{ color: 'var(--text-primary)' }}>{totalLogs.toLocaleString('vi-VN')}</strong> bản ghi
                    </div>
                    <div style={{ display: 'flex', gap: 8, alignItems: 'center' }}>
                      <button
                        className="btn btn-secondary"
                        style={{ padding: '6px 12px', fontSize: 13 }}
                        disabled={logsPage <= 1}
                        onClick={() => setLogsPage(p => Math.max(1, p - 1))}
                      >
                        &larr; Trang trước
                      </button>
                      <span style={{ fontSize: 13, fontWeight: 600, padding: '0 8px' }}>
                        Trang {logsPage} / {totalPages}
                      </span>
                      <button
                        className="btn btn-secondary"
                        style={{ padding: '6px 12px', fontSize: 13 }}
                        disabled={logsPage >= totalPages}
                        onClick={() => setLogsPage(p => Math.min(totalPages, p + 1))}
                      >
                        Trang sau &rarr;
                      </button>
                    </div>
                  </div>
                )}
              </div>
            );
          })()}
        </div>
      </div>

      {/* MODALS */}
      <ModalUser
        isOpen={isUserModalOpen}
        onClose={() => setIsUserModalOpen(false)}
        user={editingUser}
        defaultStartPin={editingUser ? getNextAvailablePin() : nextPinForModal}
        onSave={handleSaveUser}
      />

      <ModalQuickAddUser
        isOpen={isQuickAddModalOpen}
        onClose={() => setIsQuickAddModalOpen(false)}
        defaultStartPin={getNextAvailablePin()}
        onSave={(data) => {
          setIsQuickAddModalOpen(false);
          handleSaveUser(data);
        }}
      />

      <ModalExcelPreview
        isOpen={isExcelModalOpen}
        onClose={() => setIsExcelModalOpen(false)}
        excelDraft={excelDraft}
        defaultStartPin={getNextAvailablePin()}
        onGeneratePins={handleGeneratePins}
        onConfirmImport={excelActionType === 'import' ? handleConfirmExcelImport : handleConfirmExcelUpdate}
        mode={excelActionType}
      />

      <ModalSyncHistory
        isOpen={isSyncHistoryOpen}
        onClose={() => setIsSyncHistoryOpen(false)}
        syncHistory={syncHistoryData}
        onRefresh={handleOpenSyncHistory}
      />

      {/* TOASTS */}
      <ToastContainer toasts={toasts} onDismiss={(id) => setToasts(prev => prev.filter(t => t.id !== id))} />
    </div>
  );
}
