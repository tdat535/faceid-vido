'use client';

import React, { useState, useEffect } from 'react';
import { Save, ClipboardPaste } from 'lucide-react';

const parseText = (raw, defaultStartPin) => {
  const textNorm = raw.normalize('NFC');
  const lines = raw.split('\n').map(l => l.trim()).filter(l => l);
  const normLines = lines.map(l => l.normalize('NFC').toLowerCase());
  
  let mssv = '';
  let name = '';
  let dob = '';
  let className = '';

  // Extract MSSV (first contiguous number of length > 6)
  const mssvMatch = textNorm.match(/\b\d{6,15}\b/);
  if (mssvMatch) mssv = mssvMatch[0];

  // Extract DOB
  const dobMatch = textNorm.match(/\b\d{1,2}[\/\-]\d{1,2}[\/\-]\d{4}\b/);
  if (dobMatch) dob = dobMatch[0];

  // Extract Name
  const nameMatch = textNorm.match(/họ\s*tên\s*([\s\S]*?)giới\s*tính/i);
  if (nameMatch) {
    name = nameMatch[1].replace(/[\n\t\r]/g, ' ').replace(/\s+/g, ' ').trim();
    // Capitalize first letters
    name = name.split(' ').map(w => w.charAt(0).toUpperCase() + w.slice(1).toLowerCase()).join(' ');
  } else {
    const idx = normLines.findIndex(l => l.includes('họ tên'));
    if (idx !== -1 && idx + 1 < lines.length) {
        let j = idx + 1;
        let n = [];
        while(j < lines.length && !normLines[j].includes('giới tính')) {
            n.push(lines[j]);
            j++;
        }
        name = n.join(' ').replace(/\s+/g, ' ').trim();
    }
  }

  // Extract Class
  const classIdx = normLines.findIndex(l => l.includes('lớp') || l === 'lớp');
  if (classIdx !== -1 && classIdx + 1 < lines.length) {
      className = lines[classIdx + 1].trim().split(' ')[0];
  } else {
      const classMatch = textNorm.match(/lớp\s*([\s\S]*?)$/i);
      if (classMatch) {
         className = classMatch[1].replace(/[\n\t\r]/g, ' ').replace(/\s+/g, ' ').trim().split(' ')[0];
      }
  }

  // fallback for missing data
  if (!name) {
    // If we couldn't parse name by label, maybe just take the line after MSSV?
    if (mssv && lines.length > 1) {
       const mssvIdx = lines.findIndex(l => l.includes(mssv));
       if (mssvIdx !== -1 && mssvIdx + 1 < lines.length) {
          if (!lines[mssvIdx + 1].toLowerCase().includes('họ tên')) {
              // name = lines[mssvIdx + 1];
          }
       }
    }
  }

  return {
      pin: defaultStartPin || '',
      mssv: mssv || '',
      name: name || '',
      dob: dob || '',
      className: className || '',
      privilege: 0,
      cardNumber: '',
      enabled: true,
      password: ''
  };
};

export default function ModalQuickAddUser({ isOpen, onClose, onSave, defaultStartPin }) {
  const [pasteText, setPasteText] = useState('');
  const [parsedData, setParsedData] = useState(null);
  const [prevIsOpen, setPrevIsOpen] = useState(isOpen);

  if (isOpen !== prevIsOpen) {
    setPrevIsOpen(isOpen);
    if (!isOpen) {
      setPasteText('');
      setParsedData(null);
    }
  }

  if (!isOpen) return null;

  const handlePasteChange = (e) => {
    const val = e.target.value;
    setPasteText(val);
    if (!val.trim()) {
      setParsedData(null);
    } else {
      setParsedData(parseText(val, defaultStartPin));
    }
  };

  const handleSubmit = (e) => {
    e.preventDefault();
    if (!parsedData || !parsedData.pin || !parsedData.name) {
      alert("Chưa đủ thông tin (cần ít nhất PIN và Tên). Vui lòng dán lại hoặc nhập tay thêm.");
      return;
    }
    onSave(parsedData);
  };

  return (
    <div className="modal-overlay" style={{ display: 'flex' }}>
      <div className="modal">
        <div className="modal-header">
          <h2 className="modal-title">
            ⚡ Thêm người dùng nhanh (Copy & Paste)
          </h2>
          <button className="modal-close" onClick={onClose}>✕</button>
        </div>

        <form onSubmit={handleSubmit}>
          <div className="modal-body">
            <div className="form-group">
              <label className="form-label" style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
                <ClipboardPaste size={16} /> Dán nội dung copy vào đây
              </label>
              <textarea
                className="form-input"
                style={{ height: '120px', resize: 'vertical' }}
                value={pasteText}
                onChange={handlePasteChange}
                placeholder={"Ví dụ:\n2602022077\nHọ tên\nNguyễn An Phát\nGiới tính Nam\nNgày sinh 22/06/2008\nLớp 20OTC"}
                autoFocus
              />
            </div>

            {parsedData && (
              <div style={{ background: '#f8fafc', padding: '12px', borderRadius: '8px', border: '1px solid #e2e8f0', marginTop: '16px' }}>
                <h4 style={{ margin: '0 0 12px 0', fontSize: '14px', color: '#475569' }}>Kết quả nhận diện tự động:</h4>
                <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '12px' }}>
                  <div className="form-group">
                    <label className="form-label">Mã PIN *</label>
                    <input
                      type="text"
                      className="form-input"
                      value={parsedData.pin}
                      onChange={(e) => setParsedData({ ...parsedData, pin: e.target.value })}
                      required
                    />
                  </div>
                  <div className="form-group">
                    <label className="form-label">MSSV</label>
                    <input
                      type="text"
                      className="form-input"
                      value={parsedData.mssv}
                      onChange={(e) => setParsedData({ ...parsedData, mssv: e.target.value })}
                    />
                  </div>
                  <div className="form-group" style={{ gridColumn: 'span 2' }}>
                    <label className="form-label">Họ và Tên *</label>
                    <input
                      type="text"
                      className="form-input"
                      value={parsedData.name}
                      onChange={(e) => setParsedData({ ...parsedData, name: e.target.value })}
                      required
                    />
                  </div>
                  <div className="form-group">
                    <label className="form-label">Lớp</label>
                    <input
                      type="text"
                      className="form-input"
                      value={parsedData.className}
                      onChange={(e) => setParsedData({ ...parsedData, className: e.target.value })}
                    />
                  </div>
                  <div className="form-group">
                    <label className="form-label">Ngày sinh</label>
                    <input
                      type="text"
                      className="form-input"
                      value={parsedData.dob}
                      onChange={(e) => setParsedData({ ...parsedData, dob: e.target.value })}
                    />
                  </div>
                </div>
              </div>
            )}
          </div>

          <div className="modal-footer">
            <button type="button" className="btn btn-ghost" onClick={onClose}>Hủy</button>
            <button type="submit" className="btn btn-primary" disabled={!parsedData || !parsedData.pin || !parsedData.name}>
              <Save style={{ width: 16, height: 16 }} /> Lưu người dùng
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
