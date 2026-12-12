# ðŸ“– HÆ¯á»šNG DáºªN TRIá»‚N KHAI Há»† THá»NG ZKFACE TRÃŠN WINDOWS SERVER (IIS)

Há»‡ thá»‘ng bao gá»“m 2 thÃ nh pháº§n chÃ­nh:
1. **Backend C# (.NET 6 API)**: Äiá»u khiá»ƒn mÃ¡y cháº¥m cÃ´ng ZKTeco qua Standalone SDK (COM C++), lÆ°u database MySQL vÃ  tiáº¿p nháº­n quáº¹t tháº» realtime.
2. **Frontend Next.js**: Giao diá»‡n quáº£n trá»‹ web phá»¥c vá»¥ sinh viÃªn, Ä‘á»“ng bá»™ danh sÃ¡ch, xem bÃ¡o cÃ¡o Ä‘iá»ƒm danh.

---

## ðŸš€ CÃC BÆ¯á»šC TRIá»‚N KHAI TRÃŠN WINDOWS SERVER (Máº¤T 5 PHÃšT)

### BÆ¯á»šC 1: ÄÄ‚NG KÃ ZKTECO SDK VÃ€O Há»† THá»NG (Báº®T BUá»˜C)
MÃ¡y chá»§ Windows Server cáº§n Ä‘Äƒng kÃ½ COM DLL cá»§a ZKTeco:
1. Má»Ÿ thÆ° má»¥c Scripts_QuanTri.
2. Chuá»™t pháº£i vÃ o file **1_DangKy_SDK_RunAsAdmin.bat** -> chá»n **Run as administrator**.
3. MÃ n hÃ¬nh bÃ¡o *'DllRegisterServer in zkemkeeper.dll succeeded'* lÃ  thÃ nh cÃ´ng.

---

### BÆ¯á»šC 2: CÃ€I Äáº¶T BACKEND API CHáº Y DÆ¯á»šI Dáº NG WINDOWS SERVICE
> **Táº¡i sao cháº¡y Windows Service thay vÃ¬ IIS AppPool?**
> ThÆ° viá»‡n ZKTeco Standalone SDK dÃ¹ng COM ActiveX vÃ  giá»¯ káº¿t ná»‘i TCP liÃªn tá»¥c tá»›i mÃ¡y cháº¥m cÃ´ng Ä‘á»ƒ báº¯t sá»± kiá»‡n quáº¹t tháº» realtime. Náº¿u cháº¡y trong IIS AppPool, IIS sáº½ tá»± ngáº¯t tiáº¿n trÃ¬nh (Idle Timeout sau 20 phÃºt hoáº·c Recycle), lÃ m máº¥t káº¿t ná»‘i vá»›i mÃ¡y cháº¥m cÃ´ng vÃ  lá»—i phÃ¢n quyá»n COM. Cháº¡y dÆ°á»›i dáº¡ng Windows Service Ä‘áº£m báº£o há»‡ thá»‘ng online 24/7, tá»± báº­t khi server khá»Ÿi Ä‘á»™ng láº¡i.

1. Chuá»™t pháº£i vÃ o file **2_CaiDat_Windows_Service.bat** -> chá»n **Run as administrator**.
   - Script sáº½ tá»± copy mÃ£ nguá»“n Backend vÃ o C:\inetpub\zkfaceapi\.
   - Táº¡o Windows Service tÃªn lÃ  ZKFaceAPI cháº¡y cá»•ng **5005** (http://127.0.0.1:5005).
2. Má»Ÿ file C:\inetpub\zkfaceapi\appsettings.json Ä‘á»ƒ kiá»ƒm tra chuá»—i káº¿t ná»‘i MySQL vÃ  IP cÃ¡c mÃ¡y cháº¥m cÃ´ng:
   - Database MySQL: zkface_db
   - IP mÃ¡y cháº¥m cÃ´ng ZKDevices: Cáº­p nháº­t Ä‘Ãºng dáº£i IP trong máº¡ng LAN trÆ°á»ng/cÃ´ng ty.
3. Náº¿u sá»­a ppsettings.json, vÃ o services.msc restart láº¡i service ZKFaceAPI.

---

### BÆ¯á»šC 3: Cáº¤U HÃŒNH IIS (INTERNET INFORMATION SERVICES)
TrÃªn mÃ¡y chá»§ Windows Server:

#### 1. CÃ i Ä‘áº·t cÃ¡c tÃ­nh nÄƒng IIS & Module cáº§n thiáº¿t:
1. Má»Ÿ **Server Manager** -> **Add Roles and Features** -> Chá»n **Web Server (IIS)**:
   - Äáº£m báº£o Ä‘Ã£ báº­t: **Common HTTP Features** (Static Content, Default Document), **Performance** (Static Content Compression), **Security** (Request Filtering).
2. Táº£i vÃ  cÃ i Ä‘áº·t 2 module bá»• trá»£ miá»…n phÃ­ cá»§a Microsoft cho IIS:
   - **URL Rewrite 2.1**: https://www.iis.net/downloads/microsoft/url-rewrite
   - **Application Request Routing (ARR 3.0)**: https://www.iis.net/downloads/microsoft/application-request-routing
3. **Báº­t tÃ­nh nÄƒng Proxy trong IIS (Ráº¤T QUAN TRá»ŒNG)**:
   - Má»Ÿ **IIS Manager** (inetmgr).
   - Báº¥m vÃ o tÃªn Server (má»¥c cao nháº¥t bÃªn trÃ¡i).
   - Má»Ÿ biá»ƒu tÆ°á»£ng **Application Request Routing Cache**.
   - á»ž cá»™t menu bÃªn pháº£i (Actions), báº¥m **Server Proxy Settings...**.
   - **TÃ­ch chá»n Ã´ "Enable proxy"** -> Báº¥m **Apply** á»Ÿ gÃ³c pháº£i trÃªn.

#### 2. ÄÆ°a Frontend lÃªn IIS:
**CÃ¡ch A â€” Cháº¡y thÃ nh Site chÃ­nh (KhuyÃªn dÃ¹ng, truy cáº­p trá»±c tiáº¿p http://IP-Server/)**:
- Má»Ÿ Scripts_QuanTri -> Cháº¡y file **3_CapNhat_Frontend_IIS.bat** (Run as admin).
  File sáº½ copy bá»™ web vÃ o C:\inetpub\wwwroot\zkface.
- Trong **IIS Manager**, báº¥m vÃ o **Default Web Site** (hoáº·c táº¡o Website má»›i):
  + Chuá»™t pháº£i vÃ o Default Web Site -> **Basic Settings...** -> Trá» Physical path vá» C:\inetpub\wwwroot\zkface.
  + File web.config Ä‘i kÃ¨m Ä‘Ã£ tá»± Ä‘á»™ng cáº¥u hÃ¬nh:
    * /api/* -> Reverse Proxy vá» http://127.0.0.1:5005/api/*
    * /iclock/* -> Reverse Proxy vá» http://127.0.0.1:5005/iclock/* (DÃ nh cho mÃ¡y cháº¥m cÃ´ng ADMS)
    * /register.html -> Reverse Proxy vá» http://127.0.0.1:5005/register.html
    * Má»i URL SPA khÃ¡c -> Tá»± Ä‘á»™ng chuyá»ƒn tiáº¿p vá» index.html (trÃ¡nh lá»—i 404 khi F5 táº£i láº¡i trang).

**CÃ¡ch B â€” Cháº¡y dÆ°á»›i dáº¡ng Virtual Application (vÃ­ dá»¥: http://IP-Server/zkface)**:
- Táº¡o Application dÆ°á»›i Default Web Site, Ä‘áº·t Alias lÃ  zkface, Physical path lÃ  C:\inetpub\wwwroot\zkface.

---

### BÆ¯á»šC 4: Má»ž PORT TRÃŠN WINDOWS FIREWALL
Má»Ÿ **Windows Defender Firewall with Advanced Security** -> Táº¡o **Inbound Rules**:
1. **Port 80 & 443 (TCP)**: Cho phÃ©p ngÆ°á»i dÃ¹ng vÃ  mÃ¡y quÃ©t khuÃ´n máº·t truy cáº­p WebApp.
2. **Port 4370 (TCP & UDP)**: Káº¿t ná»‘i giá»¯a Server vÃ  cÃ¡c thiáº¿t bá»‹ cháº¥m cÃ´ng ZKTeco.
3. *(TÃ¹y chá»n)* Port 3306 náº¿u database MySQL Ä‘áº·t á»Ÿ mÃ¡y chá»§ riÃªng.

---

## ðŸ› ï¸ KIá»‚M TRA SAU KHI TRIá»‚N KHAI
1. Má»Ÿ trÃ¬nh duyá»‡t trÃªn mÃ¡y tÃ­nh trong máº¡ng LAN: GÃµ http://<IP-CUA-SERVER>/.
2. ÄÄƒng nháº­p há»‡ thá»‘ng báº±ng tÃ i khoáº£n quáº£n trá»‹.
3. Kiá»ƒm tra má»¥c **Cáº¥u hÃ¬nh Thiáº¿t bá»‹**: Báº¥m Káº¿t ná»‘i thiáº¿t bá»‹ ZKTeco -> Tráº¡ng thÃ¡i bÃ¡o **Online** xanh lÃ¡ lÃ  thÃ nh cÃ´ng!
4. Náº¿u mÃ¡y cháº¥m cÃ´ng dÃ¹ng giao thá»©c ADMS (Cloud Push): CÃ i Ä‘áº·t trÃªn mÃ¡y cháº¥m cÃ´ng Server IP = IP cá»§a mÃ¡y chá»§ IIS, Port = 80, thiáº¿t bá»‹ sáº½ tá»± Ä‘á»™ng liÃªn láº¡c qua /iclock/cdata.

---
*GÃ³i Ä‘Ã³ng gÃ³i Ä‘Æ°á»£c táº¡o tá»± Ä‘á»™ng bá»Ÿi Antigravity Pair-Programming.*
