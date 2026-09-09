'use client';

import React from 'react';
import { CheckCircle2, AlertCircle, AlertTriangle, X } from 'lucide-react';

export default function ToastContainer({ toasts, onDismiss }) {
  if (!toasts || toasts.length === 0) return null;

  return (
    <div className="toast-container">
      {toasts.map(t => {
        let Icon = CheckCircle2;
        let className = 'toast success';
        if (t.type === 'error') {
          Icon = AlertCircle;
          className = 'toast error';
        } else if (t.type === 'warning') {
          Icon = AlertTriangle;
          className = 'toast warning';
        }

        return (
          <div key={t.id} className={className}>
            <Icon style={{ width: 18, height: 18, flexShrink: 0 }} />
            <span style={{ flex: 1 }}>{t.message}</span>
            <button onClick={() => onDismiss(t.id)} style={{ cursor: 'pointer', border: 'none', background: 'none', color: 'inherit', opacity: 0.6 }}>
              <X style={{ width: 14, height: 14 }} />
            </button>
          </div>
        );
      })}
    </div>
  );
}
