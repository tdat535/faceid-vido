'use client';

import React from 'react';
import { History, RefreshCw } from 'lucide-react';

export default function ModalSyncHistory({ isOpen, onClose, syncHistory, onRefresh }) {
  if (!isOpen) return null;

  return (
    <div className="modal-overlay" style={{ display: 'flex' }}>
      <div className="modal modal-lg" style={{ maxWidth: '880px', width: '100%' }}>
        <div className="modal-header">
          <h2 className="modal-title" style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <History style={{ width: 20, height: 20 }} />
            📜 Lịch sử đồng bộ CSDL (`sync_history`)
          </h2>
          <button className="modal-close" onClick={onClose}>✕</button>
        </div>

        <div className="modal-body" style={{ maxHeight: '480px', overflowY: 'auto', padding: 0 }}>
          <table className="user-table" style={{ fontSize: '13px' }}>
            <thead>
              <tr>
                <th>Thời gian</th>
                <th>PIN / ID</th>
                <th>Tên người dùng</th>
                <th>Device Serial</th>
                <th>Trạng thái</th>
                <th>Mã lỗi SDK</th>
              </tr>
            </thead>
            <tbody>
              {(!syncHistory || syncHistory.length === 0) ? (
                <tr>
                  <td colSpan="6" style={{ textAlign: 'center', padding: '30px', color: 'var(--text-muted)' }}>
                    Chưa có nhật ký đồng bộ nào
                  </td>
                </tr>
              ) : (
                syncHistory.map((item, idx) => (
                  <tr key={idx}>
                    <td style={{ fontSize: '12px', color: 'var(--text-secondary)' }}>
                      {item.createdAt ? new Date(item.createdAt).toLocaleString('vi-VN') : '-'}
                    </td>
                    <td><code style={{ fontWeight: 600 }}>{item.pin}</code></td>
                    <td><b>{item.userName || '-'}</b></td>
                    <td><span className="badge badge-offline">{item.deviceId || '-'}</span></td>
                    <td>
                      {item.status === 1 ? (
                        <span className="badge badge-online">Thành công</span>
                      ) : (
                        <span className="badge badge-no-face">Thất bại</span>
                      )}
                    </td>
                    <td style={{ fontSize: '12px', color: 'var(--text-muted)' }}>
                      {item.sdkMessage || (item.errorCode ? `Lỗi #${item.errorCode}` : '-')}
                    </td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>

        <div className="modal-footer">
          <button className="btn btn-secondary" onClick={onRefresh}>
            <RefreshCw style={{ width: 14, height: 14 }} /> Làm mới
          </button>
          <button className="btn btn-ghost" onClick={onClose}>Đóng</button>
        </div>
      </div>
    </div>
  );
}
