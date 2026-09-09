'use client';

import React, { useState, useEffect } from 'react';
import { Clock, UserCheck, Menu } from 'lucide-react';

export default function Topbar({ title, userSession, onToggleSidebar }) {
  const [timeStr, setTimeStr] = useState('');

  useEffect(() => {
    const update = () => {
      const now = new Date();
      setTimeStr(now.toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit', second: '2-digit' }) + ' - ' + now.toLocaleDateString('vi-VN'));
    };
    update();
    const interval = setInterval(update, 1000);
    return () => clearInterval(interval);
  }, []);

  return (
    <header className="topbar">
      <div className="topbar-left">
        <button className="hamburger-btn" onClick={onToggleSidebar} aria-label="Toggle Sidebar">
          <Menu style={{ width: 22, height: 22 }} />
        </button>
        <div className="breadcrumb" style={{ fontWeight: 600, fontSize: 16 }}>{title}</div>
      </div>

      <div className="topbar-right">
        <div className="topbar-time">
          <Clock style={{ width: 14, height: 14, marginRight: 6, display: 'inline' }} />
          {timeStr}
        </div>

        {userSession && (
          <div className="badge badge-user" style={{ padding: '6px 12px', fontSize: 13 }}>
            <UserCheck style={{ width: 14, height: 14, marginRight: 4 }} />
            {userSession.name} ({userSession.pin})
          </div>
        )}
      </div>
    </header>
  );
}
