#!/usr/bin/env python3
"""
SchoolTunnel - Portable Tunnel Orchestrator
Single .exe dengan UI modern dark-navy (Tkinter + Pillow)
- Start/Stop php spark serve + cloudflared
- Auto update .env app.baseURL
- Byte-identical .env restore on stop
- Bundles cloudflared.exe (3.5 MB)
"""
import os
import sys
import subprocess
import threading
import time
import shutil
import tempfile
import webbrowser
import ctypes
from pathlib import Path
import tkinter as tk
from tkinter import messagebox
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageTk

# ==================== CONFIG ====================
APP_NAME = "SchoolTunnel"
APP_VERSION = "1.0.0"
VENDOR = "Kemendikbud"

# Working directory = folder where .exe runs (or _internal if bundled)
if getattr(sys, 'frozen', False):
    EXE_DIR = Path(sys.executable).parent
    # If running from dist/, look in parent for php/ and wwwroot/
    if (EXE_DIR / "php").exists() and (EXE_DIR / "wwwroot").exists():
        BASE_DIR = EXE_DIR
    else:
        BASE_DIR = EXE_DIR.parent
    # cloudflared extracted to temp
    CF_DIR = Path(tempfile.gettempdir()) / "SchoolTunnel"
    CF_DIR.mkdir(exist_ok=True)
    CLOUDFLARED_EXE = CF_DIR / "cloudflared.exe"
    # Extract bundled cloudflared
    bundled_cf = Path(sys._MEIPASS) / "cloudflared.exe"
    if bundled_cf.exists() and (not CLOUDFLARED_EXE.exists() or bundled_cf.stat().st_size != CLOUDFLARED_EXE.stat().st_size):
        shutil.copy2(bundled_cf, CLOUDFLARED_EXE)
else:
    BASE_DIR = Path(__file__).parent
    CLOUDFLARED_EXE = BASE_DIR / "cloudflared.exe"

# ==================== PATH HELPER ====================
def _get_paths(base_dir):
    """Get paths based on given BASE_DIR"""
    php_exe = base_dir / "php" / "php.exe"
    app_dir = base_dir / "wwwroot"
    env_file = app_dir / ".env"
    spark = app_dir / "spark"
    state_dir = base_dir / "tunnel-state"
    state_dir.mkdir(exist_ok=True)
    php_pid_file = state_dir / "php.pid"
    tunnel_pid_file = state_dir / "tunnel.pid"
    tunnel_url_file = state_dir / "tunnel.url"
    env_backup = state_dir / ".env.bak"
    orig_line_file = state_dir / "env-baseurl-line.orig"
    return php_exe, app_dir, env_file, spark, state_dir, php_pid_file, tunnel_pid_file, tunnel_url_file, env_backup, orig_line_file

# Initial paths (before auto-detect)
PHP_EXE, APP_DIR, ENV_FILE, SPARK, STATE_DIR, PHP_PID_FILE, TUNNEL_PID_FILE, TUNNEL_URL_FILE, ENV_BACKUP, ORIG_LINE_FILE = _get_paths(BASE_DIR)

# ==================== AUTO-DETECT E-RAPOR PATH ====================
def find_erapor_root():
    """Auto-detect e-rapor installation directory"""
    candidates = [
        BASE_DIR,  # Same folder as exe
        BASE_DIR.parent,  # Parent folder
        Path("C:/e-rapor"),
        Path("C:/erapor"),
        Path("C:/e_rapor"),
        Path("C:/Program Files/e-rapor"),
        Path("C:/Program Files (x86)/e-rapor"),
        Path("C:/xampp/htdocs/e-rapor"),
        Path("C:/xampp/htdocs/erapor"),
        Path("C:/laragon/www/e-rapor"),
        Path("C:/laragon/www/erapor"),
    ]
    # Also check all subdirs in C:/ that look like e-rapor
    try:
        for item in Path("C:/").iterdir():
            if item.is_dir() and any(kw in item.name.lower() for kw in ["erapor", "e-rapor", "rapor", "e_rapor"]):
                candidates.insert(0, item)
    except:
        pass
    
    for c in candidates:
        php_exe = c / "php" / "php.exe"
        spark = c / "wwwroot" / "spark"
        env = c / "wwwroot" / ".env"
        if php_exe.exists() and spark.exists() and env.exists():
            return c
    return None

# Override BASE_DIR if auto-detect finds it
DETECTED = find_erapor_root()
if DETECTED:
    BASE_DIR = DETECTED
    print(f"[AUTO-DETECT] Found e-rapor at: {BASE_DIR}")
else:
    print(f"[AUTO-DETECT] Not found, using BASE_DIR: {BASE_DIR}")
    print(f"  Checking: php={ (BASE_DIR / 'php' / 'php.exe').exists() }, spark={ (BASE_DIR / 'wwwroot' / 'spark').exists() }, env={ (BASE_DIR / 'wwwroot' / '.env').exists() }")

# Refresh paths after auto-detect
PHP_EXE, APP_DIR, ENV_FILE, SPARK, STATE_DIR, PHP_PID_FILE, TUNNEL_PID_FILE, TUNNEL_URL_FILE, ENV_BACKUP, ORIG_LINE_FILE = _get_paths(BASE_DIR)

PHP_PORT = 8080
LOCAL_URL = f"http://127.0.0.1:{PHP_PORT}"
CF_PROTO = "http2"

# ==================== CORE ====================
class TunnelManager:
    def __init__(self, ui_callback=None):
        self.ui_callback = ui_callback
        self.php_proc = None
        self.tunnel_proc = None
        self.tunnel_url = None
        self.running = False
    
    def log(self, level, msg):
        if self.ui_callback:
            self.ui_callback(level, msg)
        print(f"[{level}] {msg}")
    
    def _run(self, cmd, cwd=None, capture=True, timeout=30):
        try:
            if capture:
                r = subprocess.run(cmd, cwd=cwd, shell=True, capture_output=True, text=True, timeout=timeout)
                return r.returncode == 0, r.stdout + r.stderr
            else:
                p = subprocess.Popen(cmd, cwd=cwd, shell=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE, creationflags=subprocess.CREATE_NO_WINDOW)
                return True, p
        except Exception as e:
            return False, str(e)
    
    def check_prereqs(self):
        """Verify PHP and app exist"""
        missing = []
        if not PHP_EXE.exists():
            missing.append(f"PHP: {PHP_EXE}")
        if not SPARK.exists():
            missing.append(f"spark: {SPARK}")
        if not ENV_FILE.exists():
            missing.append(f".env: {ENV_FILE}")
        if not CLOUDFLARED_EXE.exists():
            missing.append(f"cloudflared: {CLOUDFLARED_EXE}")
        
        if missing:
            self.log("error", "Komponen hilang:\n" + "\n".join(missing))
            return False
        self.log("ok", "Semua komponen siap")
        return True
    
    def write_env_baseurl(self, url):
        """Write tunnel URL to .env, backup original line"""
        lines = ENV_FILE.read_text(encoding='utf-8').splitlines(keepends=True)
        orig_line = None
        new_lines = []
        found = False
        
        for line in lines:
            stripped = line.strip()
            if stripped.startswith('app.baseURL') or stripped.startswith('#app.baseURL'):
                if not found:
                    orig_line = line
                    new_lines.append(f"app.baseURL = '{url}/'\n")
                    found = True
            else:
                new_lines.append(line)
        
        if not found:
            new_lines.append(f"\napp.baseURL = '{url}/'\n")
            orig_line = "#app.baseURL = 'http://localhost:8080/'\n"
        
        ORIG_LINE_FILE.write_text(orig_line, encoding='utf-8')
        shutil.copy2(ENV_FILE, ENV_BACKUP)
        ENV_FILE.write_text(''.join(new_lines), encoding='utf-8')
        self.log("ok", f".env -> app.baseURL = '{url}/'")
        return True
    
    def restore_env(self):
        """Restore .env byte-identical"""
        if ENV_BACKUP.exists():
            shutil.copy2(ENV_BACKUP, ENV_FILE)
            ENV_BACKUP.unlink(missing_ok=True)
            ORIG_LINE_FILE.unlink(missing_ok=True)
            self.log("ok", ".env dipulihkan dari backup (byte-identik)")
            return True
        
        if ORIG_LINE_FILE.exists():
            orig_line = ORIG_LINE_FILE.read_text(encoding='utf-8')
            lines = ENV_FILE.read_text(encoding='utf-8').splitlines(keepends=True)
            new_lines = []
            replaced = False
            for line in lines:
                if 'trycloudflare' in line and line.strip().startswith('app.baseURL') and not replaced:
                    new_lines.append(orig_line)
                    replaced = True
                else:
                    new_lines.append(line)
            if replaced:
                ENV_FILE.write_text(''.join(new_lines), encoding='utf-8')
                self.log("ok", ".env dipulihkan ke baris asli")
            ORIG_LINE_FILE.unlink(missing_ok=True)
            return True
        
        # Legacy fallback
        lines = ENV_FILE.read_text(encoding='utf-8').splitlines(keepends=True)
        new_lines = [l for l in lines if not ('trycloudflare' in l and l.strip().startswith('app.baseURL'))]
        ENV_FILE.write_text(''.join(new_lines), encoding='utf-8')
        self.log("warn", ".env dipulihkan (legacy)")
        return True
    
    def is_port_listening(self, port):
        import socket
        try:
            with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as s:
                s.settimeout(0.3)
                return s.connect_ex(('127.0.0.1', port)) == 0
        except:
            return False
    
    def start_php(self):
        if self.is_port_listening(PHP_PORT):
            self.log("info", f"Port {PHP_PORT} sudah listen")
            return True
        
        cmd = f'"{PHP_EXE}" spark serve --host 127.0.0.1 --port {PHP_PORT}'
        self.log("info", f"Start PHP: {cmd}")
        
        ok, proc = self._run(cmd, cwd=str(APP_DIR), capture=False)
        if not ok:
            self.log("error", f"Gagal start PHP: {proc}")
            return False
        
        PHP_PID_FILE.write_text(str(proc.pid))
        self.php_proc = proc
        
        for _ in range(20):
            time.sleep(0.5)
            if self.is_port_listening(PHP_PORT):
                self.log("ok", f"Aplikasi jalan (PID {proc.pid}) di {LOCAL_URL}")
                return True
        
        # Failed
        stdout, stderr = proc.communicate(timeout=2)
        self.log("error", f"PHP gagal: {stderr.decode()[:300]}")
        self.stop_php()
        return False
    
    def stop_php(self):
        if PHP_PID_FILE.exists():
            try:
                pid = int(PHP_PID_FILE.read_text().strip())
                subprocess.run(f'taskkill /PID {pid} /T /F', shell=True, capture_output=True)
                PHP_PID_FILE.unlink(missing_ok=True)
                self.log("info", f"PHP (PID {pid}) dihentikan")
            except:
                pass
        # Force kill on port
        subprocess.run(f'for /f "tokens=5" %a in (\'netstat -ano ^| findstr :{PHP_PORT} ^| findstr LISTENING\') do taskkill /PID %a /F', shell=True, capture_output=True)
    
    def start_tunnel(self):
        cmd = f'"{CLOUDFLARED_EXE}" tunnel --url {LOCAL_URL} --no-autoupdate --protocol {CF_PROTO}'
        self.log("info", "Start cloudflared...")
        
        ok, proc = self._run(cmd, capture=False)
        if not ok:
            self.log("error", f"Gagal start tunnel: {proc}")
            return None
        
        TUNNEL_PID_FILE.write_text(str(proc.pid))
        self.tunnel_proc = proc
        
        for _ in range(40):
            time.sleep(1)
            try:
                line = proc.stderr.readline().decode()
                if "https://" in line and "trycloudflare.com" in line:
                    import re
                    m = re.search(r'(https://[a-z0-9-]+\.trycloudflare\.com)', line)
                    if m:
                        self.tunnel_url = m.group(1)
                        TUNNEL_URL_FILE.write_text(self.tunnel_url)
                        self.log("ok", f"URL tunnel: {self.tunnel_url}")
                        return self.tunnel_url
            except:
                pass
        
        self.log("error", "URL tunnel tidak muncul")
        self.stop_tunnel()
        return None
    
    def stop_tunnel(self):
        if TUNNEL_PID_FILE.exists():
            try:
                pid = int(TUNNEL_PID_FILE.read_text().strip())
                subprocess.run(f'taskkill /PID {pid} /T /F', shell=True, capture_output=True)
                TUNNEL_PID_FILE.unlink(missing_ok=True)
                self.log("info", f"Tunnel (PID {pid}) dihentikan")
            except:
                pass
        subprocess.run('taskkill /IM cloudflared.exe /F', shell=True, capture_output=True)
        TUNNEL_URL_FILE.unlink(missing_ok=True)
    
    def start_all(self):
        if self.running:
            return False, "Sudah berjalan"
        if not self.check_prereqs():
            return False, "Prasyarat tidak lengkap"
        
        self.log("info", "Memulai SchoolTunnel...")
        
        url = self.start_tunnel()
        if not url:
            return False, "Gagal start tunnel"
        
        if not self.write_env_baseurl(url):
            self.stop_tunnel()
            return False, "Gagal tulis .env"
        
        if not self.start_php():
            self.stop_tunnel()
            self.restore_env()
            return False, "Gagal start PHP"
        
        self.running = True
        return True, url
    
    def stop_all(self):
        self.log("info", "Menghentikan...")
        self.stop_tunnel()
        self.stop_php()
        self.restore_env()
        self.running = False
        self.tunnel_url = None
        return True, "Berhenti"


# ==================== UI ====================
WIN_W = 420
WIN_H = 520


def _load_font(name, size):
    """Load a TrueType font with fallback to default."""
    try:
        return ImageFont.truetype(name, size)
    except Exception:
        try:
            win_fonts = Path(os.environ.get("WINDIR", "C:/Windows")) / "Fonts" / name
            return ImageFont.truetype(str(win_fonts), size)
        except Exception:
            return ImageFont.load_default()


def _lerp_color(c1, c2, t):
    return tuple(int(c1[i] + (c2[i] - c1[i]) * t) for i in range(len(c1)))


def _draw_fading_line(draw, x1, y, x2, color, fade_left=True):
    """Draw a 1px horizontal line that fades smoothly toward one end."""
    steps = max(1, abs(x2 - x1))
    start = min(x1, x2)
    for i in range(steps):
        t = i / max(1, steps - 1)
        alpha_ratio = t if fade_left else (1.0 - t)
        a = int(color[3] * (alpha_ratio ** 1.3))
        if a > 0:
            draw.point((start + i, y), fill=(color[0], color[1], color[2], a))


def _draw_shield_icon(size=68, active=False):
    """Render 2x supersampled shield with globe and status checkmark badge."""
    s = size * 2
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    cx = s // 2 - 4
    top = 12
    bot = s - 14
    w = int(s * 0.68)
    left = cx - w // 2
    right = cx + w // 2
    mid_y = int(s * 0.48)

    # Shield outer glow
    glow = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    shield_pts = [
        (cx, top),
        (right, top + 14),
        (right - 4, mid_y),
        (cx, bot),
        (left + 4, mid_y),
        (left, top + 14),
    ]
    gd.polygon(shield_pts, fill=(37, 99, 235, 95))
    glow = glow.filter(ImageFilter.GaussianBlur(10))
    img = Image.alpha_composite(img, glow)
    d = ImageDraw.Draw(img)

    # Shield body
    d.polygon(shield_pts, fill=(14, 48, 118, 245), outline=(56, 189, 248, 230))
    # Inner shield border
    inner_pts = [
        (cx, top + 6),
        (right - 6, top + 18),
        (right - 10, mid_y - 2),
        (cx, bot - 8),
        (left + 10, mid_y - 2),
        (left + 6, top + 18),
    ]
    d.polygon(inner_pts, fill=(18, 72, 168, 220), outline=(96, 165, 250, 140))

    # Globe inside shield
    gx, gy = cx, int(s * 0.45)
    gr = int(s * 0.19)
    d.ellipse((gx - gr, gy - gr, gx + gr, gy + gr), outline=(255, 255, 255, 240), width=4)
    d.ellipse((gx - gr // 2, gy - gr, gx + gr // 2, gy + gr), outline=(255, 255, 255, 200), width=3)
    d.line((gx - gr, gy, gx + gr, gy), fill=(255, 255, 255, 210), width=3)
    d.arc((gx - gr, gy - gr + 4, gx + gr, gy + 2), start=20, end=160, fill=(255, 255, 255, 190), width=3)
    d.arc((gx - gr, gy - 2, gx + gr, gy + gr - 4), start=200, end=340, fill=(255, 255, 255, 190), width=3)

    # Small checkmark badge at bottom-right
    bx, by = right - 10, bot - 22
    br = 18
    badge_color = (34, 197, 94, 255) if active else (37, 139, 245, 255)
    d.ellipse((bx - br - 3, by - br - 3, bx + br + 3, by + br + 3), fill=(6, 16, 44, 255))
    d.ellipse((bx - br, by - br, bx + br, by + br), fill=badge_color)
    d.line([(bx - 8, by + 1), (bx - 2, by + 7), (bx + 9, by - 6)], fill=(255, 255, 255, 255), width=4, joint="curve")

    return img.resize((size, size), Image.Resampling.LANCZOS)


def _draw_background(w, h):
    """Create deep navy futuristic background with subtle glowing waves and corner accents."""
    bg = Image.new("RGBA", (w, h), (6, 13, 36, 255))
    d = ImageDraw.Draw(bg)

    # Vertical deep navy gradient
    top_c = (7, 15, 42)
    mid_c = (9, 22, 58)
    bot_c = (4, 10, 28)
    for y in range(h):
        if y < h * 0.55:
            c = _lerp_color(top_c, mid_c, y / (h * 0.55))
        else:
            c = _lerp_color(mid_c, bot_c, (y - h * 0.55) / (h * 0.45))
        d.line([(0, y), (w, y)], fill=c + (255,))

    # Subtle glowing blue nebula / wave accents
    fx = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    fd = ImageDraw.Draw(fx)
    fd.ellipse((w - 220, -40, w + 90, 210), fill=(29, 78, 216, 48))
    fd.ellipse((w - 180, 40, w + 60, 170), fill=(56, 189, 248, 32))
    fd.ellipse((-70, h - 120, w + 60, h + 80), fill=(29, 78, 216, 44))
    fd.ellipse((w // 2 - 110, h - 55, w // 2 + 110, h + 30), fill=(56, 189, 248, 45))
    fx = fx.filter(ImageFilter.GaussianBlur(36))
    bg = Image.alpha_composite(bg, fx)

    # Subtle diagonal wave ribbon at bottom
    wave = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    wd = ImageDraw.Draw(wave)
    wd.polygon([(0, h - 52), (w // 2, h - 18), (w, h - 46), (w, h), (0, h)], fill=(15, 46, 112, 75))
    wd.line([(0, h - 52), (w // 2, h - 18), (w, h - 46)], fill=(56, 189, 248, 70), width=2)
    wave = wave.filter(ImageFilter.GaussianBlur(2))
    bg = Image.alpha_composite(bg, wave)

    # Futuristic bottom corner tech brackets
    cd = ImageDraw.Draw(bg)
    cd.polygon([(0, h - 18), (68, h - 18), (82, h), (0, h)], fill=(12, 34, 82, 180))
    cd.line([(0, h - 18), (68, h - 18), (82, h)], fill=(37, 99, 235, 160), width=2)
    cd.polygon([(w, h - 18), (w - 68, h - 18), (w - 82, h), (w, h)], fill=(12, 34, 82, 180))
    cd.line([(w, h - 18), (w - 68, h - 18), (w - 82, h)], fill=(37, 99, 235, 160), width=2)

    return bg


def _draw_status_icon(size=64, mode="ready", ring_color=(48, 86, 154, 220)):
    """Render 2x supersampled status icon circle (checkmark for active, power for others)."""
    s = size * 2
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    cx = cy = s // 2
    r = int(s * 0.36)

    glow = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    if mode == "active":
        ImageDraw.Draw(glow).ellipse((cx - r - 10, cy - r - 10, cx + r + 10, cy + r + 10), fill=(34, 197, 94, 150))
        glow = glow.filter(ImageFilter.GaussianBlur(10))
        img = Image.alpha_composite(img, glow)
        d = ImageDraw.Draw(img)
        d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=(22, 163, 74, 255), outline=(134, 239, 172, 240), width=4)
        d.line([(cx - 18, cy + 2), (cx - 5, cy + 15), (cx + 20, cy - 13)], fill=(255, 255, 255, 255), width=8, joint="curve")
    else:
        gc = (ring_color[0], ring_color[1], ring_color[2], 70)
        ImageDraw.Draw(glow).ellipse((cx - r - 8, cy - r - 8, cx + r + 8, cy + r + 8), fill=gc)
        glow = glow.filter(ImageFilter.GaussianBlur(8))
        img = Image.alpha_composite(img, glow)
        d = ImageDraw.Draw(img)
        d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=(18, 38, 78, 235), outline=ring_color, width=3)
        pr = int(r * 0.44)
        d.arc((cx - pr, cy - pr + 2, cx + pr, cy + pr + 2), start=305, end=235, fill=(226, 232, 240, 245), width=5)
        d.line([(cx, cy - pr - 4), (cx, cy - 2)], fill=(226, 232, 240, 245), width=5)

    return img.resize((size, size), Image.Resampling.LANCZOS)


def _draw_pill_button(w, h, palette, text, icon_kind="play", hover=False, disabled=False, scale=1.0):
    """Render a 2x supersampled glossy gradient pill button."""
    sw, sh = w * 2, h * 2
    pad = round(16 * scale)  # room for outer glow
    img = Image.new("RGBA", (sw + pad * 2, sh + pad * 2), (0, 0, 0, 0))

    if disabled:
        top_c, bot_c, glow_c, border_c = (51, 65, 85), (30, 41, 59), (30, 41, 59, 0), (71, 85, 105, 180)
    elif palette == "red":
        top_c = (248, 82, 82) if hover else (235, 58, 58)
        bot_c = (195, 28, 28) if hover else (175, 22, 22)
        glow_c = (239, 68, 68, 120 if hover else 85)
        border_c = (252, 165, 165, 170)
    else:
        top_c = (56, 152, 255) if hover else (37, 130, 246)
        bot_c = (29, 88, 218) if hover else (24, 72, 195)
        glow_c = (59, 130, 246, 130 if hover else 90)
        border_c = (147, 197, 253, 180)

    # Outer glow
    if glow_c[3] > 0:
        glow = Image.new("RGBA", img.size, (0, 0, 0, 0))
        gd = ImageDraw.Draw(glow)
        gd.rounded_rectangle((pad, pad, pad + sw, pad + sh), radius=sh // 2, fill=glow_c)
        glow = glow.filter(ImageFilter.GaussianBlur(12))
        img = Image.alpha_composite(img, glow)

    # Gradient fill masked to pill shape
    grad = Image.new("RGBA", (sw, sh), (0, 0, 0, 0))
    gd = ImageDraw.Draw(grad)
    for y in range(sh):
        c = _lerp_color(top_c, bot_c, y / max(1, sh - 1))
        gd.line([(0, y), (sw, y)], fill=c + (255,))
    mask = Image.new("L", (sw, sh), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, sw - 1, sh - 1), radius=sh // 2, fill=255)
    pill = Image.new("RGBA", (sw, sh), (0, 0, 0, 0))
    pill.paste(grad, (0, 0), mask)

    # Crisp border
    pd = ImageDraw.Draw(pill)
    pd.rounded_rectangle((1, 1, sw - 2, sh - 2), radius=sh // 2, outline=border_c, width=2)

    # Icon + text centered
    font = _load_font("segoeuib.ttf", round(31 * scale))
    bbox = pd.textbbox((0, 0), text, font=font)
    tw = bbox[2] - bbox[0]
    th = bbox[3] - bbox[1]
    icon_w = round(24 * scale) if icon_kind != "none" else 0
    gap = round(18 * scale) if icon_kind != "none" else 0
    total_w = icon_w + gap + tw
    start_x = (sw - total_w) // 2
    cy = sh // 2

    if icon_kind == "play":
        r_ic = round(12 * scale)
        pts = [(start_x + round(2 * scale), cy - r_ic), (start_x + round(2 * scale), cy + r_ic), (start_x + round(22 * scale), cy)]
        pd.polygon(pts, fill=(255, 255, 255, 255))
    elif icon_kind == "stop":
        r_ic = round(11 * scale)
        pd.rounded_rectangle((start_x, cy - r_ic, start_x + round(22 * scale), cy + r_ic), radius=round(5 * scale), fill=(255, 255, 255, 255))

    tx = start_x + icon_w + gap
    ty = cy - th // 2 - bbox[1]
    pd.text((tx, ty), text, font=font, fill=(255, 255, 255, 255))

    img.paste(pill, (pad, pad), pill)
    out_w = w + pad
    out_h = h + pad
    return img.resize((out_w, out_h), Image.Resampling.LANCZOS)


class SchoolTunnelApp:
    def __init__(self):
        self.manager = TunnelManager(ui_callback=self.on_log)
        self.state = "ready"  # ready | connecting | active | stopping | error
        self.status_title = "Siap"
        self.status_sub = "Klik tombol untuk memulai tunnel"
        self.copied_msg = ""
        self._btn_hover = False
        self._btn_disabled = False
        self._photo_refs = []
        self._url_rect = None
        self._open_rect = None
        self._btn_rect = None
        self.setup_ui()

    def _enable_dark_titlebar(self):
        """Use Windows 10/11 immersive dark title bar when supported."""
        try:
            self.root.update_idletasks()
            hwnd = ctypes.windll.user32.GetParent(self.root.winfo_id())
            value = ctypes.c_int(1)
            for attr in (20, 19):
                res = ctypes.windll.dwmapi.DwmSetWindowAttribute(
                    hwnd, attr, ctypes.byref(value), ctypes.sizeof(value)
                )
                if res == 0:
                    break
        except Exception:
            pass

    def setup_ui(self):
        try:
            ctypes.windll.shcore.SetProcessDpiAwareness(1)
        except Exception:
            try:
                ctypes.windll.user32.SetProcessDPIAware()
            except Exception:
                pass

        self.root = tk.Tk()
        self.root.title("Tunnel E-RaporSD")
        self.scale = max(1.0, self.root.winfo_fpixels("1i") / 96.0)
        self.pw = round(WIN_W * self.scale)
        self.ph = round(WIN_H * self.scale)
        self.root.geometry(f"{self.pw}x{self.ph}")
        self.root.minsize(self.pw, self.ph)
        self.root.resizable(False, False)
        self.root.configure(bg="#060d24")
        self.root.protocol("WM_DELETE_WINDOW", self.on_close)

        try:
            if getattr(sys, "frozen", False):
                icon_path = Path(sys._MEIPASS) / "app.ico"
                if not icon_path.exists():
                    icon_path = Path(sys._MEIPASS) / "logo32.ico"
            else:
                icon_path = Path(__file__).parent / "ico" / "app.ico"
                if not icon_path.exists():
                    icon_path = Path(__file__).parent / "ico" / "logo32.ico"
            self.root.iconbitmap(str(icon_path))
        except Exception:
            pass

        self.center_window(self.pw, self.ph)
        self._enable_dark_titlebar()

        self.canvas = tk.Canvas(
            self.root, width=self.pw, height=self.ph, highlightthickness=0, bd=0, bg="#060d24"
        )
        self.canvas.pack(fill="both", expand=True)

        self.bg_base = _draw_background(WIN_W, WIN_H).resize((self.pw, self.ph), Image.Resampling.LANCZOS)

        self.canvas.bind("<Motion>", self._on_mouse_move)
        self.canvas.bind("<Button-1>", self._on_mouse_click)

        self._render()

    def _px(self, v):
        return round(v * self.scale)

    def _render(self):
        """Composite and draw the entire UI cleanly at native DPI onto the canvas."""
        self.canvas.delete("all")
        self._photo_refs.clear()

        px = self._px
        s = self.scale
        W, H = self.pw, self.ph

        frame = self.bg_base.copy()
        d = ImageDraw.Draw(frame)

        # ===== HEADER =====
        shield = _draw_shield_icon(size=px(64), active=(self.state == "active"))
        frame.paste(shield, (px(30), px(26)), shield)

        # Vertical divider
        d.line([(px(106), px(30)), (px(106), px(86))], fill=(71, 105, 168, 160), width=max(1, px(1)))

        # Title: "Tunnel " (white) + "E-RaporSD" (sky blue)
        f_title = _load_font("segoeuib.ttf", px(23))
        x_title = px(122)
        y_title = px(28)
        d.text((x_title, y_title), "Tunnel ", font=f_title, fill=(248, 250, 252, 255))
        t_w = d.textbbox((0, 0), "Tunnel ", font=f_title)[2]
        d.text((x_title + t_w, y_title), "E-RaporSD", font=f_title, fill=(56, 189, 248, 255))

        # Version pill
        f_ver = _load_font("segoeui.ttf", px(12))
        ver_text = f"v{APP_VERSION}"
        d.rounded_rectangle(
            (x_title, px(62), x_title + px(60), px(84)),
            radius=px(11),
            fill=(18, 34, 72, 230),
            outline=(56, 88, 148, 180),
            width=max(1, px(1)),
        )
        vb = d.textbbox((0, 0), ver_text, font=f_ver)
        d.text((x_title + (px(60) - (vb[2] - vb[0])) // 2, px(65)), ver_text, font=f_ver, fill=(203, 213, 225, 255))

        # ===== STATUS CARD =====
        cx1, cy1, cx2, cy2 = px(24), px(122), W - px(24), px(332)
        is_active = self.state == "active"
        is_warn = self.state in ("connecting", "stopping")
        is_err = self.state == "error"

        if is_active:
            card_fill = (8, 34, 42, 230)
            card_border = (34, 197, 94, 245)
            glow_color = (16, 185, 129, 75)
            line_color = (34, 197, 94, 190)
        elif is_warn:
            card_fill = (24, 28, 52, 230)
            card_border = (245, 158, 11, 220)
            glow_color = (245, 158, 11, 55)
            line_color = (245, 158, 11, 170)
        elif is_err:
            card_fill = (38, 16, 30, 230)
            card_border = (239, 68, 68, 220)
            glow_color = (239, 68, 68, 60)
            line_color = (239, 68, 68, 170)
        else:
            card_fill = (12, 27, 62, 220)
            card_border = (48, 86, 154, 190)
            glow_color = (37, 99, 235, 35)
            line_color = (96, 165, 250, 140)

        # Card outer glow + translucent card layer
        card_layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
        cl_d = ImageDraw.Draw(card_layer)
        cl_d.rounded_rectangle(
            (cx1 - px(2), cy1 - px(2), cx2 + px(2), cy2 + px(2)), radius=px(18), outline=glow_color, width=px(6)
        )
        card_layer = card_layer.filter(ImageFilter.GaussianBlur(px(8)))
        ImageDraw.Draw(card_layer).rounded_rectangle(
            (cx1, cy1, cx2, cy2), radius=px(16), fill=card_fill, outline=card_border, width=max(2, px(2))
        )

        # Status icon (overlaps top border when active, or inside top when idle)
        icx = W // 2
        icy = cy1 + px(4) if is_active else cy1 + px(52)
        line_y = cy1 + px(22) if is_active else icy
        ir = px(24)

        # Flanking fading lines on card_layer so alpha blends cleanly
        cl_d = ImageDraw.Draw(card_layer)
        _draw_fading_line(cl_d, cx1 + px(26), line_y, icx - ir - px(16), line_color, fade_left=True)
        _draw_fading_line(cl_d, icx + ir + px(16), line_y, cx2 - px(26), line_color, fade_left=False)

        frame = Image.alpha_composite(frame, card_layer)
        ic_size = px(64)
        status_ic = _draw_status_icon(
            size=ic_size,
            mode="active" if is_active else "ready",
            ring_color=card_border,
        )
        frame.paste(status_ic, (icx - ic_size // 2, icy - ic_size // 2), status_ic)
        d = ImageDraw.Draw(frame)

        # Status title & subtitle
        f_status = _load_font("segoeuib.ttf", px(23))
        f_sub = _load_font("segoeui.ttf", px(13))
        sb = d.textbbox((0, 0), self.status_title, font=f_status)
        title_y = cy1 + px(56) if is_active else cy1 + px(102)
        d.text((icx - (sb[2] - sb[0]) // 2, title_y), self.status_title, font=f_status, fill=(248, 250, 252, 255))

        sub_b = d.textbbox((0, 0), self.status_sub, font=f_sub)
        sub_y = title_y + px(36)
        d.text((icx - (sub_b[2] - sub_b[0]) // 2, sub_y), self.status_sub, font=f_sub, fill=(186, 200, 222, 255))

        # Embedded URL pill (only in active state)
        self._url_rect = None
        self._open_rect = None
        if is_active and self.manager.tunnel_url:
            ux1, uy1, ux2, uy2 = cx1 + px(16), cy2 - px(64), cx2 - px(16), cy2 - px(20)
            self._url_rect = (ux1, uy1, ux2 - px(36), uy2)
            self._open_rect = (ux2 - px(36), uy1, ux2, uy2)
            d.rounded_rectangle(
                (ux1, uy1, ux2, uy2), radius=px(12), fill=(6, 20, 36, 245), outline=(28, 78, 96, 220), width=max(1, px(1))
            )

            # Chain-link icon on left
            lx, ly = ux1 + px(20), (uy1 + uy2) // 2
            lw = max(2, px(2))
            d.arc((lx - px(8), ly - px(5), lx + px(2), ly + px(5)), start=90, end=270, fill=(56, 189, 248, 255), width=lw)
            d.arc((lx - px(2), ly - px(5), lx + px(8), ly + px(5)), start=270, end=90, fill=(56, 189, 248, 255), width=lw)
            d.line([(lx - px(4), ly), (lx + px(4), ly)], fill=(56, 189, 248, 255), width=lw)

            # URL text (fit nicely)
            url_txt = self.manager.tunnel_url
            f_url = _load_font("segoeui.ttf", px(11))
            max_uw = (ux2 - px(42)) - (ux1 + px(38))
            while d.textbbox((0, 0), url_txt, font=f_url)[2] > max_uw and len(url_txt) > 12:
                url_txt = url_txt[:-4] + "..."
            ub = d.textbbox((0, 0), url_txt, font=f_url)
            d.text((ux1 + px(38), (uy1 + uy2) // 2 - (ub[3] - ub[1]) // 2 - px(2)), url_txt, font=f_url, fill=(103, 232, 249, 255))

            # External-link icon on right
            ox, oy = ux2 - px(20), (uy1 + uy2) // 2
            d.rounded_rectangle((ox - px(7), oy - px(6), ox + px(6), oy + px(7)), radius=px(2), outline=(56, 189, 248, 230), width=lw)
            d.line([(ox, oy), (ox + px(7), oy - px(7))], fill=(56, 189, 248, 255), width=lw)
            d.line([(ox + px(3), oy - px(7)), (ox + px(7), oy - px(7)), (ox + px(7), oy - px(3))], fill=(56, 189, 248, 255), width=lw)

            if self.copied_msg:
                f_cp = _load_font("segoeui.ttf", px(11))
                cb = d.textbbox((0, 0), self.copied_msg, font=f_cp)
                d.text((icx - (cb[2] - cb[0]) // 2, cy2 - px(18)), self.copied_msg, font=f_cp, fill=(134, 239, 172, 255))

        # ===== ACTION BUTTON =====
        bw, bh = W - px(48), px(56)
        bx, by = px(24), px(362)
        self._btn_rect = (bx, by, bx + bw, by + bh)

        if self.state == "active":
            btn_img = _draw_pill_button(bw, bh, "red", "Hentikan Tunnel", "stop", hover=self._btn_hover, disabled=self._btn_disabled, scale=s)
        elif self.state == "stopping":
            btn_img = _draw_pill_button(bw, bh, "red", "Menghentikan...", "none", hover=False, disabled=True, scale=s)
        elif self.state == "connecting":
            btn_img = _draw_pill_button(bw, bh, "red", "Hentikan Tunnel", "stop", hover=self._btn_hover, disabled=self._btn_disabled, scale=s)
        else:
            btn_img = _draw_pill_button(bw, bh, "blue", "Mulai Tunnel", "play", hover=self._btn_hover, disabled=self._btn_disabled, scale=s)

        pad_off = round(8 * s)
        frame.paste(btn_img, (bx - pad_off, by - pad_off), btn_img)

        # ===== FOOTER =====
        fy = H - px(54)
        email = "arvib@fazriansyah.eu.org"
        f_foot = _load_font("segoeui.ttf", px(12))
        eb = d.textbbox((0, 0), email, font=f_foot)
        ew = eb[2] - eb[0]
        total_fw = px(22) + ew
        fx_start = (W - total_fw) // 2

        foot_layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
        fl_d = ImageDraw.Draw(foot_layer)
        _draw_fading_line(fl_d, px(28), fy + px(8), fx_start - px(14), (148, 163, 184, 140), fade_left=True)
        _draw_fading_line(fl_d, fx_start + total_fw + px(14), fy + px(8), W - px(28), (148, 163, 184, 140), fade_left=False)
        frame = Image.alpha_composite(frame, foot_layer)
        d = ImageDraw.Draw(frame)

        # Envelope icon
        ex, ey = fx_start, fy + px(2)
        d.rounded_rectangle((ex, ey, ex + px(16), ey + px(12)), radius=px(2), outline=(186, 200, 222, 220), width=max(1, px(1)))
        d.line([(ex + px(1), ey + px(1)), (ex + px(8), ey + px(7)), (ex + px(15), ey + px(1))], fill=(186, 200, 222, 220), width=max(1, px(1)))
        d.text((fx_start + px(22), fy), email, font=f_foot, fill=(203, 213, 225, 255))

        photo = ImageTk.PhotoImage(frame)
        self._photo_refs.append(photo)
        self.canvas.create_image(0, 0, anchor="nw", image=photo)

    @staticmethod
    def _in_rect(x, y, rect):
        return rect is not None and rect[0] <= x <= rect[2] and rect[1] <= y <= rect[3]

    def _on_mouse_move(self, event):
        over_btn = (not self._btn_disabled) and self._in_rect(event.x, event.y, self._btn_rect)
        over_url = self._in_rect(event.x, event.y, self._url_rect) or self._in_rect(event.x, event.y, self._open_rect)
        self.canvas.configure(cursor="hand2" if (over_btn or over_url) else "")
        if over_btn != self._btn_hover:
            self._btn_hover = over_btn
            self._render()

    def _on_mouse_click(self, event):
        if (not self._btn_disabled) and self._in_rect(event.x, event.y, self._btn_rect):
            self.on_toggle()
        elif self._in_rect(event.x, event.y, self._open_rect) and self.manager.tunnel_url:
            webbrowser.open(self.manager.tunnel_url)
        elif self._in_rect(event.x, event.y, self._url_rect) and self.manager.tunnel_url:
            self.copy_url()

    def center_window(self, w, h):
        self.root.update_idletasks()
        x = (self.root.winfo_screenwidth() // 2) - (w // 2)
        y = (self.root.winfo_screenheight() // 2) - (h // 2)
        self.root.geometry(f"+{x}+{y}")

    def on_log(self, level, msg):
        def _upd():
            if level == "ok" and "URL tunnel" in msg:
                self.state = "active"
                self.status_title = "Tunnel Aktif"
                self.status_sub = "Akses E-RaporSD Anda sudah terhubung"
                self._btn_disabled = False
                self._render()
            elif level == "ok" and "Aplikasi jalan" in msg:
                self.state = "active"
                self.status_title = "Tunnel Aktif"
                self.status_sub = "Akses E-RaporSD Anda sudah terhubung"
                self._btn_disabled = False
                self._render()
            elif level == "info" and "Menghentikan" in msg:
                self.state = "stopping"
                self.status_title = "Menghentikan..."
                self.status_sub = "Menutup tunnel dan memulihkan .env..."
                self._btn_disabled = True
                self._render()
            elif level == "ok" and "dipulihkan" in msg:
                self._reset_to_start()
            elif level == "error":
                self.state = "error"
                self.status_title = "Terjadi Kesalahan"
                self.status_sub = msg.splitlines()[0][:44]
                self._btn_disabled = False
                self._render()
        self.root.after(0, _upd)

    def on_toggle(self):
        if self.manager.running or self.state == "connecting":
            self._stop()
        else:
            self._start()

    def _start(self):
        self.state = "connecting"
        self.status_title = "Memulai..."
        self.status_sub = "Menghubungkan ke Cloudflare..."
        self._btn_disabled = False
        self._render()
        threading.Thread(target=self._start_worker, daemon=True).start()

    def _start_worker(self):
        ok, result = self.manager.start_all()
        if ok:
            self.root.after(0, self._render)
        else:
            self.on_log("error", f"Gagal: {result}")

    def _stop(self):
        self.state = "stopping"
        self.status_title = "Menghentikan..."
        self.status_sub = "Menutup tunnel dan server..."
        self._btn_disabled = True
        self._render()
        threading.Thread(target=self._stop_worker, daemon=True).start()

    def _stop_worker(self):
        ok, msg = self.manager.stop_all()
        self.on_log("ok" if ok else "error", msg)

    def _reset_to_start(self):
        self.state = "ready"
        self.status_title = "Siap"
        self.status_sub = "Klik tombol untuk memulai tunnel"
        self.copied_msg = ""
        self._btn_disabled = False
        self._render()

    def copy_url(self):
        if self.manager.tunnel_url:
            self.root.clipboard_clear()
            self.root.clipboard_append(self.manager.tunnel_url)
            self.copied_msg = "✓ URL disalin ke clipboard"
            self._render()
            self.root.after(2000, self._clear_copied)

    def _clear_copied(self):
        self.copied_msg = ""
        self._render()

    def on_close(self):
        if self.manager.running:
            if not messagebox.askyesno("Konfirmasi", "Tunnel masih berjalan. Hentikan dan keluar?"):
                return
            self.manager.stop_all()
            self.root.after(500, self.root.destroy)
        else:
            self.root.destroy()

    def run(self):
        self.root.mainloop()


# Global socket reference for single-instance lock
_lock_socket = None

def main():
    global _lock_socket
    # Single instance lock - keep socket reference alive
    import socket
    try:
        _lock_socket = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        _lock_socket.bind(('127.0.0.1', 47231))
        _lock_socket.listen(1)
    except:
        print("SchoolTunnel sudah berjalan")
        return
    
    app = SchoolTunnelApp()
    app.run()

if __name__ == "__main__":
    main()