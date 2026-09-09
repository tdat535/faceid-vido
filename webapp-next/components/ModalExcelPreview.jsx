'use client';

import React, { useState } from 'react';
import { Sparkles, Database } from 'lucide-react';

export default function ModalExcelPreview({ isOpen, onClose, excelDraft, defaultStartPin, onGeneratePins, onConfirmImport, mode = 'import' }) {
  const defaultValidPin = defaultStartPin || excelDraft?.find(u => u.pin && !isNaN(parseInt(u.pin)))?.pin || '8816001';
  const [startPin, setStartPin] = useState(defaultValidPin);

  // Điều chỉnh state khi excelDraft prop hoặc defaultStartPin thay đổi
  const [prevDraft, setPrevDraft] = useState(excelDraft);
  const [prevDefaultPin, setPrevDefaultPin] = useState(defaultStartPin);
  if (excelDraft !== prevDraft || defaultStartPin !== prevDefaultPin) {
    setPrevDraft(excelDraft);
    setPrevDefaultPin(defaultStartPin);
    setStartPin(defaultValidPin);
  }

  if (!isOpen) return null;

  const total = excelDraft ? excelDraft.length : 0;

  const handleGenClick = () => {
    if (onGeneratePins) {
      onGeneratePins(startPin);
    }
  };

  return (
    <div className="modal-overlay" style={{ display: 'flex' }}>
      <div className="modal modal-lg" style={{ width: '92vw', maxWidth: '1200px', maxHeight: '90vh', display: 'flex', flexDirection: 'column' }}>
        <div className="modal-header" style={{ padding: '18px 24px' }}>
          <h2 className="modal-title" style={{ fontSize: '18px', fontWeight: 700 }}>
            📊 Xem trước dữ liệu Import từ Excel
          </h2>
          <button className="modal-close" onClick={onClose}>✕</button>
        </div>

        <div className="modal-body" style={{ padding: '20px 24px', flex: 1, display: 'flex', flexDirection: 'column', overflow: 'hidden' }}>
          {/* Toolbar inside modal */}
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', background: 'var(--bg-accent)', padding: '14px 20px', borderRadius: '10px', marginBottom: '18px', flexWrap: 'wrap', gap: '16px', border: '1px solid var(--border)' }}>
            <div style={{ fontSize: '15px', fontWeight: 600, color: 'var(--text-main)', display: 'flex', alignItems: 'center', gap: '10px' }}>
              <span>📊 Đã đọc {total} người dùng từ file Excel</span>
              {excelDraft?.some(u => !u.pin) && (
                <span className="badge badge-no-face" style={{ fontSize: '12px', padding: '4px 10px' }}>
                  ⚠️ Chưa có PIN {mode === 'import' && '— Vui lòng bấm Generate PIN'}
                </span>
              )}
            </div>
            {mode === 'import' && (
              <div style={{ display: 'flex', alignItems: 'center', gap: '12px' }}>
                <span style={{ fontSize: '14px', fontWeight: 500, color: 'var(--text-secondary)' }}>PIN bắt đầu:</span>
                <input
                  type="number"
                  className="form-input"
                  value={startPin}
                  onChange={(e) => setStartPin(e.target.value)}
                  style={{ width: '150px', height: '40px', padding: '0 12px', fontWeight: 600, fontSize: '14px' }}
                  placeholder={defaultStartPin || "8816001"}
                />
                <button
                  className="btn btn-primary"
                  onClick={handleGenClick}
                  style={{ height: '40px', padding: '0 16px', fontSize: '14px' }}
                >
                  <Sparkles style={{ width: 16, height: 16 }} />
                  🎲 Generate PIN (Bỏ đuôi 6)
                </button>
              </div>
            )}
          </div>

          {/* Preview table wrapper */}
          <div style={{ flex: 1, maxHeight: '540px', minHeight: '300px', overflowY: 'auto', border: '1px solid var(--border)', borderRadius: '8px', background: 'var(--bg-card)' }}>
            <table className="user-table" style={{ fontSize: '13.5px', width: '100%' }}>
              <thead style={{ position: 'sticky', top: 0, background: 'var(--bg-accent)', zIndex: 2 }}>
                <tr>
                  <th style={{ width: '60px', textAlign: 'center' }}>STT</th>
                  <th>Họ và Tên</th>
                  <th style={{ width: '160px' }}>Mã PIN (ID)</th>
                  <th style={{ width: '140px' }}>MSSV</th>
                  <th style={{ width: '140px' }}>Lớp</th>
                  <th style={{ width: '130px' }}>Ngày sinh</th>
                  <th style={{ width: '140px' }}>Số thẻ</th>
                </tr>
              </thead>
              <tbody>
                {total === 0 ? (
                  <tr><td colSpan="7" style={{ textAlign: 'center', padding: '30px', color: 'var(--text-muted)' }}>Chưa có dữ liệu</td></tr>
                ) : (
                  excelDraft.map((u, i) => (
                    <tr key={i}>
                      <td style={{ color: 'var(--text-muted)', textAlign: 'center' }}>{i + 1}</td>
                      <td><b style={{ color: 'var(--text-main)', fontWeight: 600 }}>{u.name}</b></td>
                      <td>
                        {u.pin ? (
                          <code style={{ fontFamily: 'monospace', fontSize: '13.5px', color: 'var(--text-accent)', fontWeight: 700, background: 'var(--bg-accent)', padding: '2px 8px', borderRadius: '4px' }}>
                            {u.pin}
                          </code>
                        ) : (
                          <span className="badge badge-no-face" style={{ fontSize: '11px' }}>Chưa có PIN</span>
                        )}
                      </td>
                      <td>{u.mssv || '-'}</td>
                      <td>{u.className || '-'}</td>
                      <td>{u.dob || '-'}</td>
                      <td>{u.cardNumber || '-'}</td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        </div>

        <div className="modal-footer" style={{ padding: '16px 24px', borderTop: '1px solid var(--border)' }}>
          <button className="btn btn-ghost" onClick={onClose}>Hủy</button>
          <button
            className="btn btn-primary"
            onClick={onConfirmImport}
            style={{ padding: '0 24px', height: '42px', fontSize: '14px', fontWeight: 600 }}
          >
            <Database style={{ width: 16, height: 16 }} />
            {mode === 'update' ? `🔄 Cập nhật vào Database (${total} user)` : `📥 Nhập vào Database (${total} user)`}
          </button>
        </div>
      </div>
    </div>
  );
}
