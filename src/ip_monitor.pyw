"""
IP Location Monitor - Floating Window
Checks public IP location every 60 seconds, displays country/region info.
Dependencies: Python 3.x standard library only (tkinter + urllib)
"""

import tkinter as tk
import threading
import urllib.request
import json
import time


CHECK_INTERVAL = 60  # seconds
API_URL = "http://ip-api.com/json/?fields=status,query,country,regionName,city,isp"

# ─── Theme ────────────────────────────────────────────────────────────────────
BG       = "#1a1a2e"
FG_DIM   = "#8888aa"
FG_IP    = "#e0e0e0"
FG_LOC   = "#00d4ff"
FG_ISP   = "#aaaacc"
FG_CLOSE = "#ff5555"
FONT     = "Segoe UI"


class IPMonitor:
    def __init__(self):
        self.root = tk.Tk()
        self._setup_window()
        self._build_ui()

        self.running = True
        self._timer = None
        self._drag_ox = self._drag_oy = 0

        # First check immediately, then schedule
        self._schedule_check(delay=0)
        self.root.mainloop()

    # ── Window setup ──────────────────────────────────────────────────────────

    def _setup_window(self):
        r = self.root
        r.overrideredirect(True)       # No title bar / borders
        r.attributes("-topmost", True) # Always on top
        r.attributes("-alpha", 0.92)   # Slight transparency
        r.configure(bg=BG)
        r.resizable(False, False)

        # Position: top-right corner with a small margin
        sw = r.winfo_screenwidth()
        r.geometry(f"210x105+{sw - 225}+20")

    # ── UI construction ───────────────────────────────────────────────────────

    def _build_ui(self):
        root = self.root

        # Outer frame (acts as border)
        outer = tk.Frame(root, bg="#2a2a4a", padx=1, pady=1)
        outer.pack(fill="both", expand=True)

        # Inner frame
        inner = tk.Frame(outer, bg=BG, padx=8, pady=6)
        inner.pack(fill="both", expand=True)

        # Header row: title + close button
        hdr = tk.Frame(inner, bg=BG)
        hdr.pack(fill="x")

        tk.Label(hdr, text="IP Monitor", fg=FG_DIM, bg=BG,
                 font=(FONT, 8)).pack(side="left")

        tk.Button(hdr, text="✕", fg=FG_CLOSE, bg=BG, bd=0,
                  activeforeground="#ff0000", activebackground=BG,
                  font=(FONT, 8), cursor="hand2",
                  command=self._quit).pack(side="right")

        # Separator
        tk.Frame(inner, bg="#2a2a4a", height=1).pack(fill="x", pady=(2, 4))

        # IP address
        self.lbl_ip = tk.Label(inner, text="—", fg=FG_IP, bg=BG,
                               font=(FONT, 11, "bold"), anchor="w")
        self.lbl_ip.pack(fill="x")

        # Location (city, country)
        self.lbl_loc = tk.Label(inner, text="正在检测...", fg=FG_LOC, bg=BG,
                                font=(FONT, 9), anchor="w")
        self.lbl_loc.pack(fill="x")

        # ISP / last updated
        self.lbl_sub = tk.Label(inner, text="", fg=FG_ISP, bg=BG,
                                font=(FONT, 7), anchor="w")
        self.lbl_sub.pack(fill="x")

        # Right-click context menu
        self.menu = tk.Menu(root, tearoff=0, bg="#2a2a4a", fg=FG_IP,
                            activebackground="#3a3a6a",
                            font=(FONT, 9))
        self.menu.add_command(label="立即刷新", command=self._manual_refresh)
        self.menu.add_separator()
        self.menu.add_command(label="退出", command=self._quit)

        # Bind drag + right-click to every widget
        for w in (outer, inner, hdr,
                  self.lbl_ip, self.lbl_loc, self.lbl_sub):
            w.bind("<Button-1>",   self._drag_start)
            w.bind("<B1-Motion>",  self._drag_move)
            w.bind("<Button-3>",   self._show_menu)

    # ── Dragging ──────────────────────────────────────────────────────────────

    def _drag_start(self, event):
        self._drag_ox = event.x_root - self.root.winfo_x()
        self._drag_oy = event.y_root - self.root.winfo_y()

    def _drag_move(self, event):
        x = event.x_root - self._drag_ox
        y = event.y_root - self._drag_oy
        self.root.geometry(f"+{x}+{y}")

    def _show_menu(self, event):
        self.menu.tk_popup(event.x_root, event.y_root)

    # ── IP fetching ───────────────────────────────────────────────────────────

    def _schedule_check(self, delay=CHECK_INTERVAL):
        """Schedule _fetch in a daemon thread after `delay` seconds."""
        def _run():
            if delay > 0:
                time.sleep(delay)
            if self.running:
                self._fetch()
        t = threading.Thread(target=_run, daemon=True)
        t.start()

    def _fetch(self):
        try:
            req = urllib.request.Request(
                API_URL,
                headers={"User-Agent": "IPMonitor/1.0"}
            )
            with urllib.request.urlopen(req, timeout=8) as resp:
                data = json.loads(resp.read().decode())

            if data.get("status") == "success":
                ip      = data.get("query", "")
                country = data.get("country", "")
                region  = data.get("regionName", "")
                city    = data.get("city", "")
                isp     = data.get("isp", "")

                # Build location string
                parts = [p for p in [city, region, country] if p]
                # Deduplicate adjacent identical values
                deduped = []
                for p in parts:
                    if not deduped or deduped[-1] != p:
                        deduped.append(p)
                location = ", ".join(deduped) if deduped else "未知地区"

                ts = time.strftime("%H:%M")
                self.root.after(0, self._update_ui, ip, location, isp, ts)
            else:
                self.root.after(0, self._update_error, "查询失败")

        except OSError:
            self.root.after(0, self._update_error, "网络不可用")
        except Exception:
            self.root.after(0, self._update_error, "检测出错")
        finally:
            # Schedule next check
            if self.running:
                self._schedule_check(CHECK_INTERVAL)

    # ── UI update (always called from main thread via root.after) ─────────────

    def _update_ui(self, ip, location, isp, ts):
        self.lbl_ip.config(text=ip, fg=FG_IP)
        self.lbl_loc.config(text=location, fg=FG_LOC)
        sub = f"{isp[:28]}…" if len(isp) > 29 else isp
        self.lbl_sub.config(text=f"{sub}  •  {ts}")

    def _update_error(self, msg):
        self.lbl_ip.config(text="—", fg=FG_DIM)
        self.lbl_loc.config(text=msg, fg="#ff8866")
        self.lbl_sub.config(text=time.strftime("%H:%M"))

    # ── Controls ──────────────────────────────────────────────────────────────

    def _manual_refresh(self):
        self.lbl_loc.config(text="正在刷新...", fg=FG_DIM)
        self._schedule_check(delay=0)

    def _quit(self):
        self.running = False
        self.root.destroy()


if __name__ == "__main__":
    IPMonitor()
