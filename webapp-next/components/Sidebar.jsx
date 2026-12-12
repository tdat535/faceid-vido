'use client';

import React from 'react';
import { 
  LayoutDashboard, 
  Users, 
  Briefcase,
  Camera, 
  Cpu, 
  RefreshCw, 
  FileText, 
  LogOut, 
  ShieldCheck
} from 'lucide-react';
import { clearAuthSession } from '@/lib/api';

export default function Sidebar({ currentView, setCurrentView, deviceConnected, userSession, onLogout, isOpen, onClose }) {
  const navItems = [
    { id: 'dashboard', label: 'Tổng quan', icon: LayoutDashboard },
    { id: 'employees', label: 'Cán bộ / GV', icon: Briefcase },
    { id: 'users', label: 'Sinh viên (App)', icon: Users },
    { id: 'capture', label: 'Khuôn mặt', icon: Camera },
    { id: 'device', label: 'Kết nối thiết bị', icon: Cpu },
    { id: 'logs', label: 'Nhật ký điểm danh', icon: FileText }
  ];

  const handleLogout = () => {
    clearAuthSession();
    if (onLogout) onLogout();
  };

  return (
    <>
      <div className={`sidebar-overlay ${isOpen ? 'open' : ''}`} onClick={onClose} />
      <aside className={`sidebar ${isOpen ? 'open' : ''}`}>
      <div className="sidebar-brand">
        <div className="brand-icon">
          <ShieldCheck style={{ width: 22, height: 22, color: '#fff' }} />
        </div>
        <div>
          <span className="brand-name">ZKFace Manager</span>
          <span className="brand-sub">Next.js System v2.0</span>
        </div>
      </div>

      <nav className="sidebar-nav">
        <div className="nav-group-label">Menu Quản trị</div>
        {navItems.map(item => {
          const Icon = item.icon;
          const isActive = currentView === item.id;
          return (
            <button
              key={item.id}
              onClick={() => setCurrentView(item.id)}
              className={`nav-item ${isActive ? 'active' : ''}`}
            >
              <Icon />
              <span>{item.label}</span>
            </button>
          );
        })}
      </nav>

      <div className="sidebar-footer">
        <div className="device-status">
          <span className={`status-dot ${deviceConnected ? 'online' : 'offline'}`} />
          <span>{deviceConnected ? 'Thiết bị ZKTeco: Online' : 'Thiết bị: Ngoại tuyến'}</span>
        </div>

        {userSession && (
          <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', paddingTop: 8, borderTop: '1px solid var(--border)' }}>
            <div style={{ overflow: 'hidden', paddingRight: 8 }}>
              <div style={{ fontSize: 13, fontWeight: 600, color: 'var(--text-primary)', whiteSpace: 'nowrap', textOverflow: 'ellipsis', overflow: 'hidden' }}>
                {userSession.name || userSession.pin}
              </div>
              <div style={{ fontSize: 11, color: 'var(--text-muted)' }}>{userSession.role || 'Admin'}</div>
            </div>
            <button 
              onClick={handleLogout}
              className="btn btn-ghost btn-sm"
              title="Đăng xuất"
              style={{ padding: '6px 8px', color: 'var(--red)' }}
            >
              <LogOut style={{ width: 16, height: 16 }} />
            </button>
          </div>
        )}
      </div>
    </aside>
    </>
  );
}
