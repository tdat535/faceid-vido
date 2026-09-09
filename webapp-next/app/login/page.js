'use client';

import React, { useState, useEffect } from 'react';
import { useRouter } from 'next/navigation';
import { ShieldCheck, Lock, User, LogIn, Sparkles } from 'lucide-react';
import { setAuthSession, getAuthSession, getApiBase } from '@/lib/api';

export default function LoginPage() {
  const router = useRouter();
  const [username, setUsername] = useState('admin');
  const [password, setPassword] = useState('admin123');
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(false);

  useEffect(() => {
    const session = getAuthSession();
    if (session) {
      router.push('/');
    }
  }, [router]);

  const handleLogin = async (e) => {
    e.preventDefault();
    setError('');
    if (!username.trim()) {
      setError('Vui lòng nhập tên đăng nhập');
      return;
    }

    setLoading(true);
    try {
      const apiBase = await getApiBase();
      const res = await fetch(`${apiBase}/auth/login`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ username: username.trim(), password })
      });
      const data = await res.json();

      if (res.ok && data.success) {
        setAuthSession(data.token, data.user);
        router.push('/');
      } else {
        setError(data.message || 'Đăng nhập thất bại!');
      }
    } catch (err) {
      // Fallback offline login for local dev test
      if (username === 'admin' && (password === 'admin123' || password === '')) {
        setAuthSession('token_offline_admin', { pin: '00001', name: 'Quản trị viên Hệ thống', role: 'Admin' });
        router.push('/');
      } else {
        setError('Không thể kết nối đến Backend API Server (Port 5005)!');
      }
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="login-wrapper">
      <div className="login-glow-1" />
      <div className="login-glow-2" />

      <div className="login-card">
        <div style={{ textAlign: 'center', marginBottom: '32px' }}>
          <div className="brand-icon" style={{ width: '56px', height: '56px', margin: '0 auto 16px', borderRadius: '16px' }}>
            <ShieldCheck style={{ width: '32px', height: '32px', color: '#fff' }} />
          </div>
          <h1 style={{ fontSize: '24px', fontWeight: 800, letterSpacing: '-0.5px' }}>ZKFace Manager</h1>
          <p style={{ fontSize: '14px', color: 'rgba(255,255,255,0.6)', marginTop: '4px' }}>
            Hệ thống Quản lý & Đồng bộ Máy Quét Nhận Dạng Khuôn Mặt
          </p>
        </div>

        {error && (
          <div style={{ background: 'rgba(239, 68, 68, 0.2)', border: '1px solid rgba(239, 68, 68, 0.4)', color: '#fca5a5', padding: '12px 16px', borderRadius: '12px', fontSize: '13px', marginBottom: '20px', textAlign: 'center' }}>
            {error}
          </div>
        )}

        <form onSubmit={handleLogin}>
          <div className="form-group" style={{ marginBottom: '20px' }}>
            <label className="form-label" style={{ color: 'rgba(255,255,255,0.8)' }}>Tên đăng nhập / PIN</label>
            <div style={{ position: 'relative' }}>
              <User style={{ position: 'absolute', left: '14px', top: '50%', transform: 'translateY(-50%)', width: '18px', height: '18px', color: 'rgba(255,255,255,0.4)' }} />
              <input
                type="text"
                className="form-input"
                value={username}
                onChange={(e) => setUsername(e.target.value)}
                placeholder="Nhập username hoặc mã PIN..."
                style={{ paddingLeft: '42px', background: 'rgba(255,255,255,0.08)', borderColor: 'rgba(255,255,255,0.15)', color: '#fff', height: '46px' }}
                required
              />
            </div>
          </div>

          <div className="form-group" style={{ marginBottom: '28px' }}>
            <label className="form-label" style={{ color: 'rgba(255,255,255,0.8)' }}>Mật khẩu</label>
            <div style={{ position: 'relative' }}>
              <Lock style={{ position: 'absolute', left: '14px', top: '50%', transform: 'translateY(-50%)', width: '18px', height: '18px', color: 'rgba(255,255,255,0.4)' }} />
              <input
                type="password"
                className="form-input"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                placeholder="Nhập mật khẩu..."
                style={{ paddingLeft: '42px', background: 'rgba(255,255,255,0.08)', borderColor: 'rgba(255,255,255,0.15)', color: '#fff', height: '46px' }}
              />
            </div>
          </div>

          <button
            type="submit"
            disabled={loading}
            className="btn btn-primary w-full"
            style={{ height: '48px', fontSize: '15px', fontWeight: 600, borderRadius: '12px' }}
          >
            {loading ? (
              <span>Đang xác thực...</span>
            ) : (
              <>
                <LogIn style={{ width: '18px', height: '18px' }} />
                Đăng nhập Hệ thống
              </>
            )}
          </button>
        </form>

      </div>
    </div>
  );
}
