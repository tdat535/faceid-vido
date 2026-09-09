import "./globals.css";

export const metadata = {
  title: "ZKFace Manager — System Dashboard & Device Sync",
  description: "Hệ thống Quản lý Nhận dạng Khuôn mặt & Đồng bộ CSDL ZKTeco",
};

export default function RootLayout({ children }) {
  return (
    <html lang="vi">
      <body>{children}</body>
    </html>
  );
}
