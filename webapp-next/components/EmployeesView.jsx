'use client';

import React, { useState, useEffect } from 'react';
import { 
  Search, 
  Download, 
  Plus, 
  Edit, 
  Trash2, 
  RefreshCw,
  Clock, 
  Shield, 
  Sparkles,
  ChevronLeft,
  ChevronRight,
  CheckCircle,
  AlertTriangle,
  XCircle,
  Users,
  Calendar,
  UserCheck,
  Building2,
  Briefcase,
  KeyRound,
  Info
} from 'lucide-react';
import * as XLSX from 'xlsx';
import { API } from '@/lib/api';

export default function EmployeesView({ showToast }) {
  // Navigation sub-view: 'list' (Danh sách cán bộ) or 'daily' (Bảng chấm công ngày)
  const [subView, setSubView] = useState('list');

  // Employee list states
  const [employees, setEmployees] = useState([]);
  const [loading, setLoading] = useState(false);
  const [searchQuery, setSearchQuery] = useState('');
  const [deptFilter, setDeptFilter] = useState('all');
  const [scheduleFilter, setScheduleFilter] = useState('all');
  const [sortOrder, setSortOrder] = useState('default');
  const [isSyncing, setIsSyncing] = useState(false);

  // Daily Timesheet states
  const getTodayStr = () => {
    const d = new Date();
    const y = d.getFullYear();
    const m = String(d.getMonth() + 1).padStart(2, '0');
    const day = String(d.getDate()).padStart(2, '0');
    return `${y}-${m}-${day}`;
  };

  const [selectedDate, setSelectedDate] = useState(getTodayStr());
  const [dailyData, setDailyData] = useState([]);
  const [dailySummary, setDailySummary] = useState({ total: 0, present: 0, late: 0, absent: 0 });
  const [dailyDayOfWeek, setDailyDayOfWeek] = useState('');
  const [dailyLoading, setDailyLoading] = useState(false);
  const [dailyStatusFilter, setDailyStatusFilter] = useState('all'); // all, present, late, absent

  // Month & Year for Excel Export
  const now = new Date();
  const [exportMonth, setExportMonth] = useState(now.getMonth() + 1);
  const [exportYear, setExportYear] = useState(now.getFullYear());
  const [isExporting, setIsExporting] = useState(false);

  // Pagination for Employee list
  const [currentPage, setCurrentPage] = useState(1);
  const rowsPerPage = 50;

  // Modal State
  const [modalOpen, setModalOpen] = useState(false);
  const [editingEmp, setEditingEmp] = useState(null);
  const [empForm, setEmpForm] = useState({
    pin: '',
    name: '',
    department: 'Kế Toán',
    title: '',
    scheduleType: 'Standard',
    enabled: true
  });

  useEffect(() => {
    fetchEmployees();
  }, []);

  useEffect(() => {
    if (subView === 'daily') {
      fetchDailyTimesheet();
    }
  }, [subView, selectedDate, deptFilter]);

  const fetchEmployees = async () => {
    setLoading(true);
    try {
      const res = await API.get('/employees');
      if (res.ok && res.data && res.data.data) {
        setEmployees(res.data.data);
      } else {
        showToast(res.data?.message || 'Không thể tải danh sách nhân viên', 'error');
      }
    } catch (err) {
      showToast(`Lỗi: ${err.message}`, 'error');
    } finally {
      setLoading(false);
    }
  };

  const fetchDailyTimesheet = async () => {
    setDailyLoading(true);
    try {
      const deptParam = deptFilter !== 'all' ? deptFilter : 'all';
      const res = await API.get(`/timesheet/daily?date=${selectedDate}&department=${deptParam}`);
      if (res.ok && res.data && res.data.data) {
        setDailyData(res.data.data);
        setDailySummary(res.data.summary || { total: 0, present: 0, late: 0, absent: 0 });
        setDailyDayOfWeek(res.data.dayOfWeek || '');
      } else {
        showToast(res.data?.message || 'Không thể tải bảng công ngày', 'error');
      }
    } catch (err) {
      showToast(`Lỗi tải bảng công: ${err.message}`, 'error');
    } finally {
      setDailyLoading(false);
    }
  };

  // Sync all employees to ZKTeco FaceID devices
  const handleSyncToDevices = async () => {
    setIsSyncing(true);
    try {
      const res = await API.post('/employees/sync-devices', {});
      if (res.ok && res.data && res.data.success) {
        showToast(`🎉 ${res.data.message || 'Đã đồng bộ cán bộ xuống máy quét ZKTeco thành công!'}`);
      } else {
        showToast(res.data?.message || 'Đồng bộ thất bại', 'error');
      }
    } catch (err) {
      showToast(`Lỗi đồng bộ: ${err.message}`, 'error');
    } finally {
      setIsSyncing(false);
    }
  };

  // Departments list
  const departments = Array.from(new Set(employees.map(e => e.department).filter(Boolean))).sort();

  // Filter & Search Logic for Employee List
  const filteredEmployees = employees.filter(emp => {
    if (deptFilter !== 'all' && emp.department !== deptFilter) return false;
    
    if (scheduleFilter === 'Standard' && emp.scheduleType !== 'Standard') return false;
    if (scheduleFilter === 'TapVu' && emp.scheduleType !== 'TapVu') return false;
    if (scheduleFilter === 'BaoVe' && emp.scheduleType !== 'BaoVe') return false;
    if (scheduleFilter === 'enabled' && !emp.enabled) return false;
    if (scheduleFilter === 'disabled' && emp.enabled) return false;

    if (searchQuery) {
      const q = searchQuery.toLowerCase();
      const matchId = String(emp.id).includes(q);
      const matchName = emp.name?.toLowerCase().includes(q);
      const matchPin = emp.pin?.toLowerCase().includes(q);
      const matchDept = emp.department?.toLowerCase().includes(q);
      if (!matchId && !matchName && !matchPin && !matchDept) return false;
    }

    return true;
  });

  // Sort Logic
  const sortedEmployees = [...filteredEmployees].sort((a, b) => {
    if (sortOrder === 'asc') return a.name.localeCompare(b.name, 'vi');
    if (sortOrder === 'desc') return b.name.localeCompare(a.name, 'vi');
    if (sortOrder === 'id_desc') return b.id - a.id;
    if (sortOrder === 'id_asc') return a.id - b.id;
    return a.id - b.id; // Default by ID ascending (1, 2, 3...)
  });

  // Pagination
  const totalPages = Math.ceil(sortedEmployees.length / rowsPerPage) || 1;
  const paginatedEmployees = sortedEmployees.slice(
    (currentPage - 1) * rowsPerPage,
    currentPage * rowsPerPage
  );

  // Filtered Daily Data
  const filteredDailyData = dailyData.filter(item => {
    if (dailyStatusFilter === 'present' && item.status === 'Vang') return false;
    if (dailyStatusFilter === 'late' && item.status !== 'DiTre') return false;
    if (dailyStatusFilter === 'absent' && item.status !== 'Vang') return false;

    if (searchQuery) {
      const q = searchQuery.toLowerCase();
      const matchId = String(item.id).includes(q);
      const matchName = item.name?.toLowerCase().includes(q);
      const matchPin = item.pin?.toLowerCase().includes(q);
      const matchDept = item.department?.toLowerCase().includes(q);
      if (!matchId && !matchName && !matchPin && !matchDept) return false;
    }

    return true;
  });

  // Save Employee
  const handleSaveEmployee = async (e) => {
    e.preventDefault();
    if (!empForm.pin.trim() || !empForm.name.trim()) {
      showToast('Vui lòng nhập Mã PIN máy quét và Họ tên', 'error');
      return;
    }

    try {
      let res;
      if (editingEmp) {
        res = await API.put(`/employees/${editingEmp.id}`, empForm);
      } else {
        res = await API.post('/employees', empForm);
      }

      if (res.ok && res.data && res.data.success) {
        showToast(editingEmp ? 'Đã cập nhật nhân viên!' : 'Đã thêm nhân viên mới!');
        setModalOpen(false);
        setEditingEmp(null);
        fetchEmployees();
      } else {
        showToast(res.data?.message || 'Lưu thất bại', 'error');
      }
    } catch (err) {
      showToast(`Lỗi: ${err.message}`, 'error');
    }
  };

  // Delete Employee
  const handleDeleteEmployee = async (emp) => {
    if (!window.confirm(`Bạn có chắc chắn muốn xóa "${emp.name}" (ID: ${emp.id})?`)) return;
    try {
      const res = await API.delete(`/employees/${emp.id}`);
      if (res.ok) {
        showToast('Đã xóa nhân viên!');
        fetchEmployees();
      } else {
        showToast(res.data?.message || 'Xóa thất bại', 'error');
      }
    } catch (err) {
      showToast(`Lỗi: ${err.message}`, 'error');
    }
  };

  // Export Daily Timesheet Excel
  const handleExportDailyExcel = () => {
    if (filteredDailyData.length === 0) {
      showToast('Không có dữ liệu ngày để xuất!', 'warning');
      return;
    }

    const rows = [];
    rows.push(['Cao Dang Vien Dong']);
    rows.push(['BẢNG CHẤM CÔNG CÁN BỘ - GIẢNG VIÊN THEO NGÀY']);
    rows.push([`Ngày: ${selectedDate} (${dailyDayOfWeek})`]);
    rows.push([]);
    rows.push(['ID', 'Mã PIN', 'Họ và Tên', 'Phòng Ban', 'Ca Làm Việc', 'Vào 1', 'Ra 1', 'Vào 2', 'Ra 2', 'Công', 'Trạng Thái', 'Nhật Ký Quẹt']);

    filteredDailyData.forEach(item => {
      rows.push([
        item.id,
        item.pin,
        item.name,
        item.department,
        item.scheduleType,
        item.v1,
        item.r1,
        item.v2,
        item.r2,
        item.workDay,
        item.statusText,
        (item.punches || []).join(', ')
      ]);
    });

    const ws = XLSX.utils.aoa_to_sheet(rows);
    ws['!cols'] = [
      { wch: 8 },  // ID
      { wch: 14 }, // Mã PIN
      { wch: 28 }, // Tên NV
      { wch: 22 }, // Phòng Ban
      { wch: 14 }, // Ca
      { wch: 10 }, // Vào 1
      { wch: 10 }, // Ra 1
      { wch: 10 }, // Vào 2
      { wch: 10 }, // Ra 2
      { wch: 8 },  // Công
      { wch: 18 }, // Trạng Thái
      { wch: 30 }  // Log quẹt
    ];

    const wb = XLSX.utils.book_new();
    XLSX.utils.book_append_sheet(wb, ws, 'ChamCongNgay');
    XLSX.writeFile(wb, `CHAM_CONG_${selectedDate}.xlsx`);
    showToast(`Đã xuất file "CHAM_CONG_${selectedDate}.xlsx"!`);
  };

  // Export Monthly Timesheet Excel
  const handleExportTimesheetExcel = async () => {
    setIsExporting(true);
    try {
      const deptParam = deptFilter !== 'all' ? deptFilter : 'all';
      const res = await API.get(`/timesheet/monthly?month=${exportMonth}&year=${exportYear}&department=${deptParam}`);
      if (!res.ok || !res.data || !res.data.data) {
        showToast(res.data?.message || 'Không thể lấy dữ liệu bảng công để xuất', 'error');
        return;
      }

      const timesheetData = res.data.data;
      const daysCount = res.data.daysInMonth || 31;

      if (timesheetData.length === 0) {
        showToast('Không có nhân viên nào trong danh sách để xuất!', 'warning');
        return;
      }

      const rows = [];
      rows.push(['Cao Dang Vien Dong']);
      rows.push(['Lô 2, Khu CV PM Quang Trung']);
      rows.push(['BẢNG THỐNG KÊ CHẤM CÔNG CÁN BỘ - GIẢNG VIÊN']);
      rows.push([`Từ ngày 01/${exportMonth < 10 ? '0' + exportMonth : exportMonth}/${exportYear} đến ngày ${daysCount}/${exportMonth < 10 ? '0' + exportMonth : exportMonth}/${exportYear}`]);

      const headerRow5 = ['ID', 'Mã PIN', 'Tên nhân viên', 'Phòng ban', ''];
      for (let d = 1; d <= daysCount; d++) {
        headerRow5.push(d);
      }
      headerRow5.push('Ngày công (NT)');
      rows.push(headerRow5);

      const headerRow6 = ['', '', '', '', ''];
      for (let d = 1; d <= daysCount; d++) {
        const sampleDay = timesheetData[0]?.days?.find(x => x.day === d);
        headerRow6.push(sampleDay ? sampleDay.dayOfWeek : '');
      }
      headerRow6.push('');
      rows.push(headerRow6);

      timesheetData.forEach(emp => {
        const v1Row = [emp.id, emp.pin, emp.name, emp.department, 'Vào 1'];
        const r1Row = ['', '', '', '', 'Ra 1'];
        const v2Row = ['', '', '', '', 'Vào 2'];
        const r2Row = ['', '', '', '', 'Ra 2'];

        for (let d = 1; d <= daysCount; d++) {
          const dData = emp.days?.find(x => x.day === d);
          v1Row.push(dData?.v1 || '');
          r1Row.push(dData?.r1 || '');
          v2Row.push(dData?.v2 || '');
          r2Row.push(dData?.r2 || '');
        }

        v1Row.push(emp.totalWorkDays);
        r1Row.push('');
        v2Row.push('');
        r2Row.push('');

        rows.push(v1Row);
        rows.push(r1Row);
        rows.push(v2Row);
        rows.push(r2Row);
      });

      const ws = XLSX.utils.aoa_to_sheet(rows);
      ws['!cols'] = [
        { wch: 8 },  // ID
        { wch: 14 }, // Mã PIN
        { wch: 28 }, // Tên NV
        { wch: 22 }, // Phòng ban
        { wch: 8 },  // Vào/Ra
        ...Array.from({ length: daysCount }, () => ({ wch: 7 })),
        { wch: 15 }  // Tổng ngày công
      ];

      const wb = XLSX.utils.book_new();
      XLSX.utils.book_append_sheet(wb, ws, 'Thống kê');
      const fileName = `BANG_CONG_T${exportMonth}.${exportYear}.xlsx`;
      XLSX.writeFile(wb, fileName);
      showToast(`Đã xuất file "${fileName}" thành công!`);
    } catch (err) {
      showToast(`Lỗi xuất Excel: ${err.message}`, 'error');
    } finally {
      setIsExporting(false);
    }
  };

  // Helper date shifting
  const shiftDate = (days) => {
    const current = new Date(selectedDate);
    current.setDate(current.getDate() + days);
    const y = current.getFullYear();
    const m = String(current.getMonth() + 1).padStart(2, '0');
    const d = String(current.getDate()).padStart(2, '0');
    setSelectedDate(`${y}-${m}-${d}`);
  };

  return (
    <div>
      {/* 0. VIEW TABS (SWITCH BETWEEN EMPLOYEE LIST & DAILY TIMESHEET) */}
      <div style={{ 
        display: 'flex', 
        alignItems: 'center', 
        justifyContent: 'space-between', 
        marginBottom: 24, 
        flexWrap: 'wrap', 
        gap: 12,
        background: '#ffffff',
        padding: '12px 16px',
        borderRadius: 14,
        border: '1px solid #e2e8f0',
        boxShadow: '0 1px 3px rgba(0,0,0,0.02)'
      }}>
        <div style={{ display: 'flex', background: '#f1f5f9', padding: '4px', borderRadius: '10px', gap: 4 }}>
          <button
            onClick={() => { setSubView('list'); setSearchQuery(''); }}
            style={{
              display: 'flex',
              alignItems: 'center',
              gap: 8,
              padding: '8px 18px',
              borderRadius: '8px',
              border: 'none',
              fontWeight: 700,
              fontSize: 13,
              cursor: 'pointer',
              background: subView === 'list' ? '#ffffff' : 'transparent',
              color: subView === 'list' ? 'var(--primary)' : '#64748b',
              boxShadow: subView === 'list' ? '0 1px 3px rgba(0,0,0,0.08)' : 'none',
              transition: 'all 0.2s'
            }}
          >
            <Users style={{ width: 16, height: 16 }} />
            Danh Sách Cán Bộ ({employees.length})
          </button>

          <button
            onClick={() => { setSubView('daily'); setSearchQuery(''); }}
            style={{
              display: 'flex',
              alignItems: 'center',
              gap: 8,
              padding: '8px 18px',
              borderRadius: '8px',
              border: 'none',
              fontWeight: 700,
              fontSize: 13,
              cursor: 'pointer',
              background: subView === 'daily' ? '#ffffff' : 'transparent',
              color: subView === 'daily' ? 'var(--primary)' : '#64748b',
              boxShadow: subView === 'daily' ? '0 1px 3px rgba(0,0,0,0.08)' : 'none',
              transition: 'all 0.2s'
            }}
          >
            <Calendar style={{ width: 16, height: 16 }} />
            Bảng Chấm Công Theo Ngày
          </button>
        </div>

        {/* Global Action: Sync to Device */}
        <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
          <button 
            className="btn btn-secondary" 
            onClick={handleSyncToDevices}
            disabled={isSyncing}
            style={{ 
              backgroundColor: '#ffffff', 
              borderColor: 'var(--primary)', 
              color: 'var(--primary)', 
              fontWeight: 700,
              borderRadius: 8,
              padding: '8px 16px'
            }}
            title="Nạp toàn bộ mã PIN và Tên xuống các máy quét ZKTeco"
          >
            <RefreshCw style={{ width: 15, height: 15 }} className={isSyncing ? 'spin' : ''} />
            {isSyncing ? 'Đang đồng bộ...' : 'Đồng bộ máy quét'}
          </button>
        </div>
      </div>

      {/* ======================================================== */}
      {/* 1. SUB-VIEW A: DANH SÁCH CÁN BỘ / GIẢNG VIÊN             */}
      {/* ======================================================== */}
      {subView === 'list' && (
        <>
          {/* View Header with Responsive Modern Filter Bar */}
          <div style={{
            background: '#ffffff',
            borderRadius: 14,
            border: '1px solid #e2e8f0',
            padding: '18px 20px',
            marginBottom: 20,
            boxShadow: '0 1px 3px rgba(0,0,0,0.02)'
          }}>
            {/* Title row */}
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 12, marginBottom: 16 }}>
              <div>
                <h1 style={{ fontSize: 18, fontWeight: 800, color: '#0f172a', margin: 0 }}>
                  Quản lý Cán bộ / Giảng viên
                  <span style={{ fontSize: 13, fontWeight: 600, color: 'var(--primary)', backgroundColor: '#eff6ff', padding: '2px 8px', borderRadius: 6, marginLeft: 8 }}>
                    {filteredEmployees.length} nhân sự
                  </span>
                </h1>
                <p style={{ fontSize: 12, color: '#64748b', margin: '3px 0 0 0' }}>
                  Hồ sơ nhân sự, mã PIN nhận diện trên máy chấm công ZKTeco và phân bổ ca làm việc
                </p>
              </div>

              {/* Action buttons: Excel + Add */}
              <div style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
                {/* Month/Year selector for Excel */}
                <div style={{ 
                  display: 'flex', 
                  alignItems: 'center', 
                  gap: 4, 
                  background: '#f8fafc', 
                  padding: '4px 6px', 
                  borderRadius: 8, 
                  border: '1px solid #e2e8f0' 
                }}>
                  <select
                    value={exportMonth}
                    onChange={(e) => setExportMonth(parseInt(e.target.value))}
                    style={{ border: 'none', background: 'transparent', fontWeight: 600, fontSize: 12, color: '#1e293b', outline: 'none', cursor: 'pointer' }}
                    title="Tháng xuất bảng công"
                  >
                    {Array.from({ length: 12 }, (_, i) => i + 1).map(m => (
                      <option key={m} value={m}>Tháng {m}</option>
                    ))}
                  </select>
                  <span style={{ color: '#cbd5e1' }}>/</span>
                  <select
                    value={exportYear}
                    onChange={(e) => setExportYear(parseInt(e.target.value))}
                    style={{ border: 'none', background: 'transparent', fontWeight: 600, fontSize: 12, color: '#1e293b', outline: 'none', cursor: 'pointer' }}
                    title="Năm xuất bảng công"
                  >
                    {[2025, 2026, 2027].map(y => (
                      <option key={y} value={y}>{y}</option>
                    ))}
                  </select>
                </div>

                {/* Excel Export Button */}
                <button 
                  className="btn btn-secondary" 
                  onClick={handleExportTimesheetExcel}
                  disabled={isExporting}
                  style={{
                    backgroundColor: '#ffffff',
                    border: '1px solid #cbd5e1',
                    borderRadius: 8,
                    fontWeight: 600,
                    fontSize: 13,
                    padding: '8px 14px'
                  }}
                >
                  <Download style={{ width: 15, height: 15 }} className={isExporting ? 'spin' : ''} />
                  {isExporting ? 'Đang xuất...' : 'Xuất Excel Tháng'}
                </button>

                {/* Add Employee Button */}
                <button 
                  className="btn btn-primary" 
                  onClick={() => {
                    setEditingEmp(null);
                    setEmpForm({
                      pin: '',
                      name: '',
                      department: deptFilter !== 'all' ? deptFilter : 'Kế Toán',
                      title: '',
                      scheduleType: 'Standard',
                      enabled: true
                    });
                    setModalOpen(true);
                  }}
                  style={{
                    borderRadius: 8,
                    fontWeight: 700,
                    fontSize: 13,
                    padding: '8px 16px',
                    boxShadow: '0 2px 4px rgba(37, 99, 235, 0.2)'
                  }}
                >
                  <Plus style={{ width: 16, height: 16 }} /> Thêm cán bộ
                </button>
              </div>
            </div>

            {/* Filter controls row */}
            <div style={{
              display: 'flex',
              alignItems: 'center',
              gap: 10,
              flexWrap: 'wrap',
              paddingTop: 14,
              borderTop: '1px solid #f1f5f9'
            }}>
              {/* Search box */}
              <div style={{
                display: 'flex',
                alignItems: 'center',
                gap: 8,
                background: '#f8fafc',
                border: '1px solid #cbd5e1',
                borderRadius: 8,
                padding: '6px 12px',
                flex: '1 1 240px',
                minWidth: 200
              }}>
                <Search style={{ width: 15, height: 15, color: '#94a3b8', flexShrink: 0 }} />
                <input
                  type="text"
                  placeholder="Tìm theo ID, PIN, tên, phòng ban..."
                  value={searchQuery}
                  onChange={(e) => { setSearchQuery(e.target.value); setCurrentPage(1); }}
                  style={{
                    border: 'none',
                    outline: 'none',
                    background: 'transparent',
                    fontSize: 13,
                    color: '#0f172a',
                    width: '100%'
                  }}
                />
              </div>

              {/* Department filter */}
              <div style={{ position: 'relative', flex: '0 1 180px' }}>
                <select
                  value={deptFilter}
                  onChange={(e) => { setDeptFilter(e.target.value); setCurrentPage(1); }}
                  style={{
                    width: '100%',
                    padding: '8px 12px',
                    backgroundColor: '#ffffff',
                    border: '1px solid #cbd5e1',
                    borderRadius: 8,
                    fontSize: 13,
                    fontWeight: 600,
                    color: '#1e293b',
                    outline: 'none',
                    cursor: 'pointer'
                  }}
                >
                  <option value="all">📂 Tất cả phòng ban</option>
                  {departments.map(d => (
                    <option key={d} value={d}>{d}</option>
                  ))}
                </select>
              </div>

              {/* Sort */}
              <div style={{ position: 'relative', flex: '0 1 170px' }}>
                <select
                  value={sortOrder}
                  onChange={(e) => { setSortOrder(e.target.value); setCurrentPage(1); }}
                  style={{
                    width: '100%',
                    padding: '8px 12px',
                    backgroundColor: '#ffffff',
                    border: '1px solid #cbd5e1',
                    borderRadius: 8,
                    fontSize: 13,
                    fontWeight: 600,
                    color: '#1e293b',
                    outline: 'none',
                    cursor: 'pointer'
                  }}
                >
                  <option value="default">🔢 Sắp xếp ID (1, 2, 3...)</option>
                  <option value="id_desc">🔢 ID giảm dần</option>
                  <option value="asc">🔤 Tên A-Z</option>
                  <option value="desc">🔤 Tên Z-A</option>
                </select>
              </div>

              {/* Reset filter button if active */}
              {(searchQuery || deptFilter !== 'all' || scheduleFilter !== 'all' || sortOrder !== 'default') && (
                <button
                  onClick={() => {
                    setSearchQuery('');
                    setDeptFilter('all');
                    setScheduleFilter('all');
                    setSortOrder('default');
                    setCurrentPage(1);
                  }}
                  style={{
                    border: 'none',
                    background: 'transparent',
                    color: '#64748b',
                    fontSize: 12,
                    fontWeight: 600,
                    cursor: 'pointer',
                    textDecoration: 'underline',
                    padding: '4px 8px'
                  }}
                >
                  Đặt lại lọc
                </button>
              )}
            </div>

            {/* Shift Pill Filters */}
            <div style={{ display: 'flex', gap: 6, marginTop: 14, flexWrap: 'wrap' }}>
              {[
                { id: 'all', label: 'Tất cả ca' },
                { id: 'Standard', label: '🏢 Ca Chuẩn (7h30 - 17h)' },
                { id: 'TapVu', label: '🧹 Tạp Vụ (4 lần/ngày)' },
                { id: 'BaoVe', label: '🛡️ Bảo Vệ (Ca 24h)' },
                { id: 'enabled', label: '🟢 Đang công tác' },
                { id: 'disabled', label: '🔴 Đã khóa' }
              ].map(f => {
                const isActive = scheduleFilter === f.id;
                return (
                  <button
                    key={f.id}
                    onClick={() => { setScheduleFilter(f.id); setCurrentPage(1); }}
                    style={{
                      padding: '5px 12px',
                      borderRadius: 20,
                      border: isActive ? '1px solid var(--primary)' : '1px solid #e2e8f0',
                      backgroundColor: isActive ? 'var(--primary)' : '#f8fafc',
                      color: isActive ? '#ffffff' : '#475569',
                      fontSize: 12,
                      fontWeight: isActive ? 700 : 500,
                      cursor: 'pointer',
                      transition: 'all 0.15s',
                      boxShadow: isActive ? '0 1px 3px rgba(37,99,235,0.2)' : 'none'
                    }}
                  >
                    {f.label}
                  </button>
                );
              })}
            </div>
          </div>

          {/* Employees Table */}
          <div className="user-table-wrapper">
            <table className="user-table">
              <thead>
                <tr>
                  <th style={{ width: 70, textAlign: 'center' }}>ID</th>
                  <th style={{ width: 130 }}>Mã PIN Máy</th>
                  <th>Họ và Tên</th>
                  <th>Phòng Ban</th>
                  <th>Ca Làm Việc</th>
                  <th style={{ width: 130 }}>Trạng thái</th>
                  <th style={{ textAlign: 'right', width: 100 }}>Thao tác</th>
                </tr>
              </thead>
              <tbody>
                {loading ? (
                  <tr>
                    <td colSpan="7" style={{ textAlign: 'center', padding: 40, color: 'var(--text-muted)' }}>
                      <RefreshCw style={{ width: 20, height: 20, margin: '0 auto 8px', display: 'block' }} className="spin" />
                      Đang tải danh sách cán bộ / giảng viên...
                    </td>
                  </tr>
                ) : paginatedEmployees.length === 0 ? (
                  <tr>
                    <td colSpan="7" style={{ textAlign: 'center', padding: 40, color: 'var(--text-muted)' }}>
                      Không tìm thấy cán bộ / giảng viên nào
                    </td>
                  </tr>
                ) : (
                  paginatedEmployees.map((emp) => {
                    return (
                      <tr key={emp.id}>
                        <td style={{ textAlign: 'center', fontWeight: 700, color: '#64748b' }}>{emp.id}</td>
                        <td>
                          <code style={{ fontWeight: 700, color: 'var(--primary)', fontSize: 13 }}>{emp.pin}</code>
                        </td>
                        <td>
                          <b>{emp.name}</b>
                        </td>
                        <td>
                          <span className="badge badge-user" style={{ backgroundColor: '#f1f5f9', color: '#334155', fontWeight: 600 }}>
                            {emp.department}
                          </span>
                        </td>
                        <td>
                          {emp.scheduleType === 'BaoVe' ? (
                            <span className="badge badge-admin" style={{ backgroundColor: '#e0f2fe', color: '#0369a1' }}>
                              <Shield style={{ width: 12, height: 12, marginRight: 4, display: 'inline' }} />
                              Bảo Vệ (Ca 24h)
                            </span>
                          ) : emp.scheduleType === 'TapVu' ? (
                            <span className="badge" style={{ backgroundColor: '#f3e8ff', color: '#7e22ce' }}>
                              <Sparkles style={{ width: 12, height: 12, marginRight: 4, display: 'inline' }} />
                              Tạp Vụ (4 lần/ngày)
                            </span>
                          ) : (
                            <span className="badge badge-has-face" style={{ backgroundColor: '#dcfce7', color: '#15803d' }}>
                              <Clock style={{ width: 12, height: 12, marginRight: 4, display: 'inline' }} />
                              Chuẩn (7h30 - 17h)
                            </span>
                          )}
                        </td>
                        <td>
                          {emp.enabled ? (
                            <span className="badge badge-has-face">Hoạt động</span>
                          ) : (
                            <span className="badge badge-error">Đã khóa</span>
                          )}
                        </td>
                        <td style={{ textAlign: 'right' }}>
                          <div style={{ display: 'inline-flex', gap: 6 }}>
                            <button
                              className="btn btn-ghost btn-sm"
                              title="Chỉnh sửa"
                              onClick={() => {
                                setEditingEmp(emp);
                                setEmpForm({
                                  pin: emp.pin,
                                  name: emp.name,
                                  department: emp.department,
                                  title: emp.title || '',
                                  scheduleType: emp.scheduleType || 'Standard',
                                  enabled: emp.enabled
                                });
                                setModalOpen(true);
                              }}
                            >
                              <Edit style={{ width: 14, height: 14 }} />
                            </button>
                            <button
                              className="btn btn-ghost btn-sm"
                              title="Xóa"
                              style={{ color: 'var(--red)' }}
                              onClick={() => handleDeleteEmployee(emp)}
                            >
                              <Trash2 style={{ width: 14, height: 14 }} />
                            </button>
                          </div>
                        </td>
                      </tr>
                    );
                  })
                )}
              </tbody>
            </table>
          </div>

          {/* Pagination */}
          {totalPages > 1 && (
            <div className="pagination">
              <span className="pagination-info">
                Hiển thị {(currentPage - 1) * rowsPerPage + 1} - {Math.min(currentPage * rowsPerPage, sortedEmployees.length)} / {sortedEmployees.length} cán bộ
              </span>
              <div className="pagination-controls">
                <button
                  className="btn btn-secondary btn-sm"
                  onClick={() => setCurrentPage(p => Math.max(1, p - 1))}
                  disabled={currentPage === 1}
                >
                  <ChevronLeft style={{ width: 14, height: 14 }} />
                </button>
                <span style={{ fontSize: 13, padding: '0 8px', fontWeight: 600 }}>
                  Trang {currentPage} / {totalPages}
                </span>
                <button
                  className="btn btn-secondary btn-sm"
                  onClick={() => setCurrentPage(p => Math.min(totalPages, p + 1))}
                  disabled={currentPage === totalPages}
                >
                  <ChevronRight style={{ width: 14, height: 14 }} />
                </button>
              </div>
            </div>
          )}
        </>
      )}

      {/* ======================================================== */}
      {/* 2. SUB-VIEW B: BẢNG CHẤM CÔNG THEO NGÀY (TIỆN XEM)        */}
      {/* ======================================================== */}
      {subView === 'daily' && (
        <>
          {/* Header Controls with Modern Responsive Box */}
          <div style={{
            background: '#ffffff',
            borderRadius: 14,
            border: '1px solid #e2e8f0',
            padding: '18px 20px',
            marginBottom: 20,
            boxShadow: '0 1px 3px rgba(0,0,0,0.02)'
          }}>
            {/* Title & Actions row */}
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 12, marginBottom: 16 }}>
              <div>
                <h1 style={{ fontSize: 18, fontWeight: 800, color: '#0f172a', margin: 0, display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
                  <span>Bảng Chấm Công Ngày {selectedDate.split('-').reverse().join('/')}</span>
                  <span style={{ fontSize: 13, fontWeight: 700, color: '#2563eb', backgroundColor: '#eff6ff', padding: '2px 10px', borderRadius: 6 }}>
                    Thứ {dailyDayOfWeek}
                  </span>
                </h1>
                <p style={{ fontSize: 12, color: '#64748b', margin: '3px 0 0 0' }}>
                  Theo dõi lượt ra vào thực tế của cán bộ, giáo viên, nhân viên tạp vụ &amp; bảo vệ 24h
                </p>
              </div>

              {/* Action Buttons: Refresh + Export */}
              <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                <button 
                  className="btn btn-secondary" 
                  onClick={async () => {
                    setDailyLoading(true);
                    try {
                      const res = await API.post(`/timesheet/recalculate?date=${selectedDate}`);
                      if (res.ok && res.data?.success) {
                        showToast(`🎉 ${res.data.message}`);
                        await fetchDailyTimesheet();
                      } else {
                        showToast(res.data?.message || 'Lỗi tính lại bảng công', 'error');
                      }
                    } catch (err) {
                      showToast(`Lỗi: ${err.message}`, 'error');
                    } finally {
                      setDailyLoading(false);
                    }
                  }}
                  disabled={dailyLoading}
                  style={{
                    backgroundColor: '#ffffff',
                    border: '1px solid #10b981',
                    color: '#059669',
                    borderRadius: 8,
                    fontWeight: 700,
                    fontSize: 13,
                    padding: '8px 14px'
                  }}
                  title="Tính lại công cho tất cả nhân viên ngày này theo nhật ký quẹt mới nhất"
                >
                  <RefreshCw style={{ width: 14, height: 14 }} className={dailyLoading ? 'spin' : ''} />
                  Tính lại công
                </button>

                <button 
                  className="btn btn-secondary" 
                  onClick={fetchDailyTimesheet}
                  disabled={dailyLoading}
                  style={{
                    backgroundColor: '#ffffff',
                    border: '1px solid #cbd5e1',
                    borderRadius: 8,
                    fontWeight: 600,
                    fontSize: 13,
                    padding: '8px 12px'
                  }}
                  title="Tải lại dữ liệu"
                >
                  <RefreshCw style={{ width: 15, height: 15 }} className={dailyLoading ? 'spin' : ''} />
                </button>

                <button 
                  className="btn btn-primary" 
                  onClick={handleExportDailyExcel}
                  style={{
                    borderRadius: 8,
                    fontWeight: 700,
                    fontSize: 13,
                    padding: '8px 16px',
                    boxShadow: '0 2px 4px rgba(37, 99, 235, 0.2)'
                  }}
                  title="Tải bảng công ngày này về Excel"
                >
                  <Download style={{ width: 16, height: 16 }} /> Xuất Excel Ngày
                </button>
              </div>
            </div>

            {/* Filter controls row */}
            <div style={{
              display: 'flex',
              alignItems: 'center',
              gap: 10,
              flexWrap: 'wrap',
              paddingTop: 14,
              borderTop: '1px solid #f1f5f9'
            }}>
              {/* Date Navigation Pill */}
              <div style={{
                display: 'flex',
                alignItems: 'center',
                gap: 4,
                background: '#f8fafc',
                padding: '4px 8px',
                borderRadius: 8,
                border: '1px solid #cbd5e1'
              }}>
                <button 
                  type="button"
                  onClick={() => shiftDate(-1)}
                  title="Ngày trước"
                  style={{ border: 'none', background: 'transparent', cursor: 'pointer', padding: 4, color: '#64748b', display: 'flex' }}
                >
                  <ChevronLeft style={{ width: 16, height: 16 }} />
                </button>
                
                <input
                  type="date"
                  value={selectedDate}
                  onChange={(e) => setSelectedDate(e.target.value)}
                  style={{
                    border: 'none',
                    outline: 'none',
                    background: 'transparent',
                    fontWeight: 700,
                    fontSize: 13,
                    color: '#0f172a',
                    cursor: 'pointer',
                    padding: '0 4px'
                  }}
                />

                <button 
                  type="button"
                  onClick={() => shiftDate(1)}
                  title="Ngày sau"
                  style={{ border: 'none', background: 'transparent', cursor: 'pointer', padding: 4, color: '#64748b', display: 'flex' }}
                >
                  <ChevronRight style={{ width: 16, height: 16 }} />
                </button>

                <button
                  type="button"
                  onClick={() => setSelectedDate(getTodayStr())}
                  style={{
                    border: 'none',
                    backgroundColor: '#e0f2fe',
                    color: '#0369a1',
                    fontSize: 11,
                    fontWeight: 700,
                    padding: '3px 8px',
                    borderRadius: 6,
                    cursor: 'pointer',
                    marginLeft: 4
                  }}
                >
                  Hôm nay
                </button>
              </div>

              {/* Department Filter */}
              <div style={{ position: 'relative', flex: '0 1 180px' }}>
                <select
                  value={deptFilter}
                  onChange={(e) => setDeptFilter(e.target.value)}
                  style={{
                    width: '100%',
                    padding: '8px 12px',
                    backgroundColor: '#ffffff',
                    border: '1px solid #cbd5e1',
                    borderRadius: 8,
                    fontSize: 13,
                    fontWeight: 600,
                    color: '#1e293b',
                    outline: 'none',
                    cursor: 'pointer'
                  }}
                >
                  <option value="all">📂 Tất cả phòng ban</option>
                  {departments.map(d => (
                    <option key={d} value={d}>{d}</option>
                  ))}
                </select>
              </div>

              {/* Search Box */}
              <div style={{
                display: 'flex',
                alignItems: 'center',
                gap: 8,
                background: '#f8fafc',
                border: '1px solid #cbd5e1',
                borderRadius: 8,
                padding: '6px 12px',
                flex: '1 1 200px',
                minWidth: 180
              }}>
                <Search style={{ width: 15, height: 15, color: '#94a3b8', flexShrink: 0 }} />
                <input
                  type="text"
                  placeholder="Tìm theo ID, PIN, tên..."
                  value={searchQuery}
                  onChange={(e) => setSearchQuery(e.target.value)}
                  style={{
                    border: 'none',
                    outline: 'none',
                    background: 'transparent',
                    fontSize: 13,
                    color: '#0f172a',
                    width: '100%'
                  }}
                />
              </div>

              {/* Reset filter button if active */}
              {(searchQuery || deptFilter !== 'all') && (
                <button
                  onClick={() => {
                    setSearchQuery('');
                    setDeptFilter('all');
                  }}
                  style={{
                    border: 'none',
                    background: 'transparent',
                    color: '#64748b',
                    fontSize: 12,
                    fontWeight: 600,
                    cursor: 'pointer',
                    textDecoration: 'underline',
                    padding: '4px 8px'
                  }}
                >
                  Đặt lại lọc
                </button>
              )}
            </div>
          </div>

          {/* Daily KPI Summary Cards */}
          <div className="stats-grid" style={{ marginBottom: 16 }}>
            <div 
              className={`stat-card ${dailyStatusFilter === 'all' ? 'active' : ''}`}
              style={{ cursor: 'pointer', border: dailyStatusFilter === 'all' ? '2px solid var(--primary)' : '1px solid var(--border)' }}
              onClick={() => setDailyStatusFilter('all')}
            >
              <div className="stat-icon total"><Users /></div>
              <div className="stat-info">
                <div className="stat-value">{dailySummary.total}</div>
                <div className="stat-label">Tổng Nhân Sự</div>
              </div>
            </div>

            <div 
              className={`stat-card ${dailyStatusFilter === 'present' ? 'active' : ''}`}
              style={{ cursor: 'pointer', border: dailyStatusFilter === 'present' ? '2px solid #16a34a' : '1px solid var(--border)' }}
              onClick={() => setDailyStatusFilter('present')}
            >
              <div className="stat-icon online" style={{ backgroundColor: '#dcfce7', color: '#16a34a' }}><CheckCircle /></div>
              <div className="stat-info">
                <div className="stat-value" style={{ color: '#16a34a' }}>{dailySummary.present}</div>
                <div className="stat-label">Có Mặt Trong Ngày</div>
              </div>
            </div>

            <div 
              className={`stat-card ${dailyStatusFilter === 'late' ? 'active' : ''}`}
              style={{ cursor: 'pointer', border: dailyStatusFilter === 'late' ? '2px solid #eab308' : '1px solid var(--border)' }}
              onClick={() => setDailyStatusFilter('late')}
            >
              <div className="stat-icon sync" style={{ backgroundColor: '#fef9c3', color: '#ca8a04' }}><AlertTriangle /></div>
              <div className="stat-info">
                <div className="stat-value" style={{ color: '#ca8a04' }}>{dailySummary.late}</div>
                <div className="stat-label">Đi Trễ (&gt; 07:35)</div>
              </div>
            </div>

            <div 
              className={`stat-card ${dailyStatusFilter === 'absent' ? 'active' : ''}`}
              style={{ cursor: 'pointer', border: dailyStatusFilter === 'absent' ? '2px solid #ef4444' : '1px solid var(--border)' }}
              onClick={() => setDailyStatusFilter('absent')}
            >
              <div className="stat-icon failed" style={{ backgroundColor: '#fee2e2', color: '#dc2626' }}><XCircle /></div>
              <div className="stat-info">
                <div className="stat-value" style={{ color: '#dc2626' }}>{dailySummary.absent}</div>
                <div className="stat-label">Chưa Quẹt / Vắng</div>
              </div>
            </div>
          </div>

          {/* Daily Attendance Table */}
          <div className="user-table-wrapper">
            <table className="user-table">
              <thead>
                <tr>
                  <th style={{ width: 60, textAlign: 'center' }}>ID</th>
                  <th style={{ width: 110 }}>Mã PIN</th>
                  <th>Họ và Tên</th>
                  <th>Phòng Ban</th>
                  <th style={{ width: 130 }}>Ca</th>
                  <th style={{ width: 95, textAlign: 'center' }}>Vào 1</th>
                  <th style={{ width: 95, textAlign: 'center' }}>Ra 1</th>
                  <th style={{ width: 95, textAlign: 'center' }}>Vào 2</th>
                  <th style={{ width: 95, textAlign: 'center' }}>Ra 2</th>
                  <th style={{ width: 80, textAlign: 'center' }}>Công</th>
                  <th style={{ width: 140 }}>Trạng Thái</th>
                  <th>Nhật Ký Quẹt</th>
                </tr>
              </thead>
              <tbody>
                {dailyLoading ? (
                  <tr>
                    <td colSpan="12" style={{ textAlign: 'center', padding: 40, color: 'var(--text-muted)' }}>
                      <RefreshCw style={{ width: 20, height: 20, margin: '0 auto 8px', display: 'block' }} className="spin" />
                      Đang phân tích dữ liệu điểm danh ngày {selectedDate}...
                    </td>
                  </tr>
                ) : filteredDailyData.length === 0 ? (
                  <tr>
                    <td colSpan="12" style={{ textAlign: 'center', padding: 40, color: 'var(--text-muted)' }}>
                      Không có dữ liệu chấm công cho ngày này
                    </td>
                  </tr>
                ) : (
                  filteredDailyData.map((item) => {
                    const isAbsent = item.status === 'Vang';
                    const isLate = item.status === 'DiTre';
                    const isFull = item.workDay >= 1.0;

                    return (
                      <tr key={item.id} style={{ backgroundColor: isAbsent ? '#fafafa' : 'white' }}>
                        <td style={{ textAlign: 'center', fontWeight: 700, color: '#64748b' }}>{item.id}</td>
                        <td>
                          <code style={{ fontWeight: 700, color: 'var(--primary)', fontSize: 13 }}>{item.pin}</code>
                        </td>
                        <td>
                          <b>{item.name}</b>
                        </td>
                        <td>
                          <span className="badge badge-user" style={{ backgroundColor: '#f1f5f9', color: '#334155' }}>
                            {item.department}
                          </span>
                        </td>
                        <td>
                          <span style={{ fontSize: 12, color: 'var(--text-muted)' }}>
                            {item.scheduleType === 'BaoVe' ? 'Bảo Vệ (24h)' : item.scheduleType === 'TapVu' ? 'Tạp Vụ' : 'Chuẩn (7h30)'}
                          </span>
                        </td>

                        {/* Vào 1 */}
                        <td style={{ textAlign: 'center' }}>
                          {item.v1 && item.v1 !== 'V' ? (
                            <span style={{
                              display: 'inline-block',
                              padding: '2px 8px',
                              borderRadius: 6,
                              fontSize: 12,
                              fontWeight: 700,
                              backgroundColor: isLate ? '#fef9c3' : '#dcfce7',
                              color: isLate ? '#854d0e' : '#15803d'
                            }}>
                              {item.v1}
                            </span>
                          ) : (
                            <span style={{ color: '#cbd5e1' }}>—</span>
                          )}
                        </td>

                        {/* Ra 1 */}
                        <td style={{ textAlign: 'center' }}>
                          {item.r1 ? (
                            <span style={{
                              display: 'inline-block',
                              padding: '2px 8px',
                              borderRadius: 6,
                              fontSize: 12,
                              fontWeight: 700,
                              backgroundColor: '#e0f2fe',
                              color: '#0369a1'
                            }}>
                              {item.r1}
                            </span>
                          ) : (
                            <span style={{ color: '#cbd5e1' }}>—</span>
                          )}
                        </td>

                        {/* Vào 2 */}
                        <td style={{ textAlign: 'center' }}>
                          {item.v2 ? (
                            <span style={{
                              display: 'inline-block',
                              padding: '2px 8px',
                              borderRadius: 6,
                              fontSize: 12,
                              fontWeight: 700,
                              backgroundColor: '#f3e8ff',
                              color: '#7e22ce'
                            }}>
                              {item.v2}
                            </span>
                          ) : (
                            <span style={{ color: '#cbd5e1' }}>—</span>
                          )}
                        </td>

                        {/* Ra 2 */}
                        <td style={{ textAlign: 'center' }}>
                          {item.r2 ? (
                            <span style={{
                              display: 'inline-block',
                              padding: '2px 8px',
                              borderRadius: 6,
                              fontSize: 12,
                              fontWeight: 700,
                              backgroundColor: '#f3e8ff',
                              color: '#7e22ce'
                            }}>
                              {item.r2}
                            </span>
                          ) : (
                            <span style={{ color: '#cbd5e1' }}>—</span>
                          )}
                        </td>

                        {/* Ngày công */}
                        <td style={{ textAlign: 'center' }}>
                          <span style={{
                            fontWeight: 700,
                            fontSize: 13,
                            color: isFull ? '#16a34a' : item.workDay > 0 ? '#ca8a04' : '#94a3b8'
                          }}>
                            {item.workDay > 0 ? item.workDay.toFixed(1) : '0'}
                          </span>
                        </td>

                        {/* Trạng thái */}
                        <td>
                          {item.status === 'DangTruc' ? (
                            <span className="badge" style={{ backgroundColor: '#e0f2fe', color: '#0369a1', fontSize: 11, fontWeight: 600 }}>
                              🛡️ Đang trực 24h
                            </span>
                          ) : item.status === 'NghiCa' ? (
                            <span className="badge" style={{ backgroundColor: '#f1f5f9', color: '#64748b', fontSize: 11 }}>
                              🌙 Nghỉ sau trực
                            </span>
                          ) : isAbsent ? (
                            <span className="badge badge-error" style={{ fontSize: 11 }}>Vắng mặt</span>
                          ) : isLate ? (
                            <span className="badge" style={{ backgroundColor: '#fef08a', color: '#854d0e', fontSize: 11 }}>
                              <AlertTriangle style={{ width: 11, height: 11, marginRight: 3, display: 'inline' }} />
                              Đi trễ
                            </span>
                          ) : isFull ? (
                            <span className="badge badge-has-face" style={{ fontSize: 11 }}>
                              <CheckCircle style={{ width: 11, height: 11, marginRight: 3, display: 'inline' }} />
                              Đủ công
                            </span>
                          ) : item.workDay === 0 ? (
                            <span className="badge" style={{ backgroundColor: '#fff7ed', color: '#c2410c', fontSize: 11, border: '1px solid #ffedd5' }} title="Mới quẹt vào ca, chưa quẹt về">
                              Chưa quẹt về
                            </span>
                          ) : (
                            <span className="badge" style={{ backgroundColor: '#f1f5f9', color: '#475569', fontSize: 11 }}>
                              Nửa công
                            </span>
                          )}
                        </td>

                        {/* Chi tiết log quẹt */}
                        <td>
                          {item.punches && item.punches.length > 0 ? (
                            <div style={{ display: 'flex', gap: 4, flexWrap: 'wrap' }}>
                              {item.punches.map((p, pIdx) => (
                                <span key={pIdx} style={{
                                  fontSize: 11,
                                  fontFamily: 'monospace',
                                  padding: '1px 5px',
                                  borderRadius: 4,
                                  background: '#f1f5f9',
                                  color: '#334155',
                                  border: '1px solid #e2e8f0'
                                }}>
                                  {p}
                                </span>
                              ))}
                            </div>
                          ) : (
                            <span style={{ color: '#94a3b8', fontSize: 12 }}>Chưa có lượt quét</span>
                          )}
                        </td>
                      </tr>
                    );
                  })
                )}
              </tbody>
            </table>
          </div>
        </>
      )}

      {/* ======================================================== */}
      {/* 3. MODAL THÊM / SỬA CÁN BỘ (GIAO DIỆN HIỆN ĐẠI & SANG TRỌNG) */}
      {/* ======================================================== */}
      {modalOpen && (
        <div 
          className="modal-overlay" 
          onClick={() => setModalOpen(false)}
          style={{
            position: 'fixed',
            inset: 0,
            backgroundColor: 'rgba(15, 23, 42, 0.65)',
            backdropFilter: 'blur(4px)',
            display: 'flex',
            alignItems: 'center',
            justifyContent: 'center',
            zIndex: 9999,
            padding: 16
          }}
        >
          <div 
            className="modal-content" 
            onClick={(e) => e.stopPropagation()} 
            style={{ 
              maxWidth: 520, 
              width: '100%',
              backgroundColor: '#ffffff',
              borderRadius: 16,
              boxShadow: '0 25px 50px -12px rgba(0, 0, 0, 0.25)',
              border: '1px solid #e2e8f0',
              overflow: 'hidden',
              animation: 'fadeIn 0.2s ease-out'
            }}
          >
            {/* Modal Header */}
            <div style={{
              padding: '20px 24px',
              borderBottom: '1px solid #f1f5f9',
              background: 'linear-gradient(135deg, #f8fafc 0%, #f1f5f9 100%)',
              display: 'flex',
              alignItems: 'center',
              justifyContent: 'space-between'
            }}>
              <div style={{ display: 'flex', alignItems: 'center', gap: 12 }}>
                <div style={{
                  width: 40,
                  height: 40,
                  borderRadius: 10,
                  backgroundColor: editingEmp ? '#eff6ff' : '#ecfdf5',
                  color: editingEmp ? '#2563eb' : '#059669',
                  display: 'flex',
                  alignItems: 'center',
                  justifyContent: 'center',
                  boxShadow: '0 2px 4px rgba(0,0,0,0.04)'
                }}>
                  {editingEmp ? <Edit style={{ width: 20, height: 20 }} /> : <UserCheck style={{ width: 20, height: 20 }} />}
                </div>
                <div>
                  <h3 style={{ fontSize: 17, fontWeight: 700, color: '#0f172a', margin: 0 }}>
                    {editingEmp ? `Chỉnh sửa Cán bộ (ID: #${editingEmp.id})` : 'Thêm Cán Bộ / Giảng Viên Mới'}
                  </h3>
                  <p style={{ fontSize: 12, color: '#64748b', margin: '2px 0 0 0' }}>
                    {editingEmp ? 'Cập nhật thông tin nhận diện và loại ca làm việc' : 'Khai báo hồ sơ nhân sự để quản lý chấm công FaceID'}
                  </p>
                </div>
              </div>
              <button 
                type="button"
                onClick={() => setModalOpen(false)}
                style={{
                  width: 32,
                  height: 32,
                  borderRadius: 8,
                  border: 'none',
                  backgroundColor: 'transparent',
                  color: '#94a3b8',
                  fontSize: 20,
                  cursor: 'pointer',
                  display: 'flex',
                  alignItems: 'center',
                  justifyContent: 'center',
                  transition: 'background-color 0.15s'
                }}
                onMouseEnter={(e) => { e.currentTarget.style.backgroundColor = '#e2e8f0'; e.currentTarget.style.color = '#334155'; }}
                onMouseLeave={(e) => { e.currentTarget.style.backgroundColor = 'transparent'; e.currentTarget.style.color = '#94a3b8'; }}
              >
                ×
              </button>
            </div>

            <form onSubmit={handleSaveEmployee}>
              <div style={{ padding: '24px', display: 'flex', flexDirection: 'column', gap: 16 }}>
                
                {/* 1. Mã PIN máy */}
                <div style={{
                  padding: 12,
                  backgroundColor: '#f8fafc',
                  borderRadius: 10,
                  border: '1px solid #e2e8f0'
                }}>
                  <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', marginBottom: 6 }}>
                    <label style={{ fontSize: 13, fontWeight: 700, color: '#1e293b', display: 'flex', alignItems: 'center', gap: 6 }}>
                      <KeyRound style={{ width: 15, height: 15, color: 'var(--primary)' }} />
                      Mã PIN máy quét FaceID <span style={{ color: '#ef4444' }}>*</span>
                    </label>
                    <span style={{ fontSize: 11, fontWeight: 600, color: '#3b82f6', backgroundColor: '#dbeafe', padding: '2px 8px', borderRadius: 4 }}>
                      Quan trọng
                    </span>
                  </div>
                  <input
                    type="text"
                    className="input"
                    style={{
                      fontFamily: 'monospace',
                      fontWeight: 700,
                      fontSize: 15,
                      letterSpacing: '0.5px',
                      backgroundColor: '#ffffff'
                    }}
                    placeholder="VD: 535484, 8816311, 101, 1701068..."
                    value={empForm.pin}
                    onChange={(e) => setEmpForm(prev => ({ ...prev, pin: e.target.value }))}
                    required
                  />
                  <div style={{ display: 'flex', gap: 6, alignItems: 'flex-start', marginTop: 8, fontSize: 11, color: '#64748b', lineHeight: 1.4 }}>
                    <Info style={{ width: 14, height: 14, color: '#3b82f6', flexShrink: 0, marginTop: 1 }} />
                    <span>
                      Nếu nhân sự <b>đã từng là sinh viên</b> hoặc <b>đã đăng ký khuôn mặt trước đó</b>, hãy nhập đúng <b>mã PIN sinh viên</b> tại đây để dùng chung khuôn mặt mà không cần quét lại!
                    </span>
                  </div>
                </div>

                {/* 2. Họ và Tên */}
                <div>
                  <label style={{ display: 'block', fontSize: 13, fontWeight: 700, color: '#1e293b', marginBottom: 6 }}>
                    Họ và Tên cán bộ / giảng viên <span style={{ color: '#ef4444' }}>*</span>
                  </label>
                  <input
                    type="text"
                    className="input"
                    placeholder="Ví dụ: Nguyễn Thành Đạt"
                    value={empForm.name}
                    onChange={(e) => setEmpForm({ ...empForm, name: e.target.value })}
                    required
                    style={{ fontSize: 14 }}
                  />
                </div>

                {/* 3. Phòng Ban & Chức Danh */}
                <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 14 }}>
                  <div>
                    <label style={{ display: 'block', fontSize: 13, fontWeight: 700, color: '#1e293b', marginBottom: 6 }}>
                      Phòng Ban / Khoa <span style={{ color: '#ef4444' }}>*</span>
                    </label>
                    <input
                      type="text"
                      className="input"
                      placeholder="IT, Tuyển Sinh, Kế Toán..."
                      value={empForm.department}
                      onChange={(e) => setEmpForm({ ...empForm, department: e.target.value })}
                      required
                      style={{ fontSize: 13 }}
                    />
                  </div>
                  <div>
                    <label style={{ display: 'block', fontSize: 13, fontWeight: 700, color: '#1e293b', marginBottom: 6 }}>
                      Chức danh / Vị trí
                    </label>
                    <input
                      type="text"
                      className="input"
                      placeholder="Chuyên viên, Giảng viên..."
                      value={empForm.title}
                      onChange={(e) => setEmpForm({ ...empForm, title: e.target.value })}
                      style={{ fontSize: 13 }}
                    />
                  </div>
                </div>

                {/* 4. Ca Làm Việc */}
                <div>
                  <label style={{ display: 'block', fontSize: 13, fontWeight: 700, color: '#1e293b', marginBottom: 6 }}>
                    Chế độ Ca Làm Việc
                  </label>
                  <div style={{ position: 'relative' }}>
                    <select
                      className="input"
                      style={{
                        paddingRight: 32,
                        fontWeight: 600,
                        color: '#0f172a',
                        fontSize: 13,
                        cursor: 'pointer'
                      }}
                      value={empForm.scheduleType}
                      onChange={(e) => setEmpForm({ ...empForm, scheduleType: e.target.value })}
                    >
                      <option value="Standard">🏢 Khối Chuẩn (Hành chính 7h30 - 17h00)</option>
                      <option value="TapVu">🧹 Tạp Vụ (4 lượt quẹt / ngày: Vào 1, Ra 1, Vào 2, Ra 2)</option>
                      <option value="BaoVe">🛡️ Bảo Vệ (Ca 24h: 6h sáng nay - 6h sáng mai)</option>
                    </select>
                  </div>
                </div>

                {/* 5. Trạng thái hoạt động */}
                <div style={{
                  padding: '10px 14px',
                  backgroundColor: '#f1f5f9',
                  borderRadius: 10,
                  display: 'flex',
                  alignItems: 'center',
                  justifyContent: 'space-between'
                }}>
                  <div>
                    <span style={{ fontSize: 13, fontWeight: 700, color: '#1e293b', display: 'block' }}>
                      Kích hoạt chấm công
                    </span>
                    <span style={{ fontSize: 11, color: '#64748b' }}>
                      Cho phép nhận diện FaceID và tự động tính công
                    </span>
                  </div>
                  <label style={{ position: 'relative', display: 'inline-block', width: 44, height: 24, margin: 0, cursor: 'pointer' }}>
                    <input
                      type="checkbox"
                      checked={empForm.enabled}
                      onChange={(e) => setEmpForm({ ...empForm, enabled: e.target.checked })}
                      style={{ opacity: 0, width: 0, height: 0 }}
                    />
                    <span style={{
                      position: 'absolute',
                      cursor: 'pointer',
                      top: 0,
                      left: 0,
                      right: 0,
                      bottom: 0,
                      backgroundColor: empForm.enabled ? '#10b981' : '#cbd5e1',
                      transition: '0.2s',
                      borderRadius: 24
                    }}>
                      <span style={{
                        position: 'absolute',
                        content: '""',
                        height: 18,
                        width: 18,
                        left: empForm.enabled ? 22 : 3,
                        bottom: 3,
                        backgroundColor: 'white',
                        transition: '0.2s',
                        borderRadius: '50%',
                        boxShadow: '0 1px 3px rgba(0,0,0,0.3)'
                      }} />
                    </span>
                  </label>
                </div>

              </div>

              {/* Modal Footer */}
              <div style={{
                padding: '16px 24px',
                borderTop: '1px solid #f1f5f9',
                backgroundColor: '#f8fafc',
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'flex-end',
                gap: 10
              }}>
                <button 
                  type="button" 
                  className="btn btn-secondary" 
                  onClick={() => setModalOpen(false)}
                  style={{
                    padding: '8px 18px',
                    borderRadius: 8,
                    fontSize: 13,
                    fontWeight: 600
                  }}
                >
                  Hủy bỏ
                </button>
                <button 
                  type="submit" 
                  className="btn btn-primary"
                  style={{
                    padding: '8px 22px',
                    borderRadius: 8,
                    fontSize: 13,
                    fontWeight: 700,
                    boxShadow: '0 2px 4px rgba(37, 99, 235, 0.2)'
                  }}
                >
                  {editingEmp ? 'Lưu thay đổi' : 'Tạo mới cán bộ'}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}
