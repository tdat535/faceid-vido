'use client';

import React, { useState } from 'react';
import { Save } from 'lucide-react';

export default function ModalUser({ isOpen, onClose, user, defaultStartPin, onSave }) {
  const initialData = {
    id: user?.id || null,
    pin: user?.pin || (!user ? defaultStartPin || '' : ''),
    name: user?.name || '',
    mssv: user?.mssv || '',
    className: user?.className || '',
    dob: user?.dob || '',
    privilege: user?.privilege ?? 0,
    password: user?.password || '',
    cardNumber: user?.cardNumber || '',
    enabled: user?.enabled !== false
  };

  const [formData, setFormData] = useState(initialData);

  // Điều chỉnh state khi user prop hoặc defaultStartPin thay đổi
  const [prevUser, setPrevUser] = useState(user);
  const [prevDefaultPin, setPrevDefaultPin] = useState(defaultStartPin);
  if (user !== prevUser || defaultStartPin !== prevDefaultPin) {
    setPrevUser(user);
    setPrevDefaultPin(defaultStartPin);
    setFormData(initialData);
  }

  if (!isOpen) return null;

  const handleSubmit = (e) => {
    e.preventDefault();
    if (!formData.pin.trim() || !formData.name.trim()) return;
    onSave(formData);
  };

  return (
    <div className="modal-overlay" style={{ display: 'flex' }}>
      <div className="modal">
        <div className="modal-header">
          <h2 className="modal-title">
            {user ? '✏️ Chỉnh sửa người dùng' : '👤 Thêm người dùng mới'}
          </h2>
          <button className="modal-close" onClick={onClose}>✕</button>
        </div>

        <form onSubmit={handleSubmit}>
          <div className="modal-body">
            <div className="form-group">
              <label className="form-label">Mã người dùng (PIN/ID) *</label>
              <input
                type="text"
                className="form-input"
                value={formData.pin}
                onChange={(e) => setFormData({ ...formData, pin: e.target.value })}
                placeholder={defaultStartPin ? `Ví dụ: ${defaultStartPin}` : "Nhập mã PIN..."}
                required
              />
            </div>

            <div className="form-group">
              <label className="form-label">Họ và Tên *</label>
              <input
                type="text"
                className="form-input"
                value={formData.name}
                onChange={(e) => setFormData({ ...formData, name: e.target.value })}
                placeholder="Nhập họ và tên..."
                required
              />
            </div>

            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '12px' }}>
              <div className="form-group">
                <label className="form-label">MSSV</label>
                <input
                  type="text"
                  className="form-input"
                  value={formData.mssv}
                  onChange={(e) => setFormData({ ...formData, mssv: e.target.value })}
                  placeholder="Mã số SV"
                />
              </div>
              <div className="form-group">
                <label className="form-label">Lớp</label>
                <input
                  type="text"
                  className="form-input"
                  value={formData.className}
                  onChange={(e) => setFormData({ ...formData, className: e.target.value })}
                  placeholder="Lớp học"
                />
              </div>
            </div>

            <div className="form-group">
              <label className="form-label">Ngày sinh</label>
              <input
                type="text"
                className="form-input"
                value={formData.dob}
                onChange={(e) => setFormData({ ...formData, dob: e.target.value })}
                placeholder="Ví dụ: 01/01/2000"
              />
            </div>

            <div className="form-group">
              <label className="form-label">Chức quyền (Privilege)</label>
              <select
                className="form-input"
                value={formData.privilege}
                onChange={(e) => setFormData({ ...formData, privilege: parseInt(e.target.value) || 0 })}
              >
                <option value={0}>Học sinh / Người dùng (User - 0)</option>
                <option value={6}>Quản lý bộ phận (Manager - 6)</option>
                <option value={14}>⭐ Siêu quản trị toàn quyền (Super Admin - 14)</option>
              </select>
            </div>

            <div className="form-group">
              <label className="form-label">Số thẻ RFID / Từ</label>
              <input
                type="text"
                className="form-input"
                value={formData.cardNumber}
                onChange={(e) => setFormData({ ...formData, cardNumber: e.target.value })}
                placeholder="Số thẻ..."
              />
            </div>
          </div>

          <div className="modal-footer">
            <button type="button" className="btn btn-ghost" onClick={onClose}>Hủy</button>
            <button type="submit" className="btn btn-primary">
              <Save style={{ width: 16, height: 16 }} /> Lưu thông tin
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
