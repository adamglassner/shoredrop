//go:build windows || darwin

package ui

import (
	"fmt"

	"porthawk/internal/core"
)

// The Hawkline interface: the dark left sidebar used by the Bytehawk Studio
// Hawk apps (GuardHawk, CraftHawk, NoteHawk…), with pages for Files,
// Transfers and the Activity log. The Classic interface keeps PortHawk's
// original header, menu bar and bottom queue panel. Both share every widget;
// only the layout and the chrome painted around them differ.

// Hawkline pages.
const (
	pageFiles = iota
	pageTransfers
	pageLog
)

const sidebarW = 248

func (m *MainWindow) hawkline() bool { return m.S.Interface != "classic" }

// setInterface switches between "hawkline" and "classic" and remembers it.
func (m *MainWindow) setInterface(mode string) {
	if mode != "classic" {
		mode = "hawkline"
	}
	if m.S.Interface == mode {
		return
	}
	m.S.Interface = mode
	m.S.Save()
	m.layout()
	name := map[string]string{"hawkline": "Hawkline", "classic": "Classic"}[mode]
	m.log.Add(core.LogInfo, "Interface set to %s", name)
}

func (m *MainWindow) setPage(pg int) {
	m.page = pg
	m.layout()
	switch pg {
	case pageFiles:
		m.w.SetFocusWidget(m.active.list)
	case pageTransfers:
		m.w.SetFocusWidget(m.queueView)
	case pageLog:
		m.w.SetFocusWidget(m.logView)
	}
}

// sidebarTop is where the sidebar's navigation starts (below the logo; on
// macOS the logo sits below the traffic-light buttons).
func (m *MainWindow) sidebarTop() int {
	S := m.w.S
	top := S(22)
	if nativeChrome {
		top += S(26)
	}
	return top + S(34) + S(18)
}

// ---------------------------------------------------------------- layout

func (m *MainWindow) layoutHawkline() {
	w := m.w
	W, H := w.w, w.h
	S := w.S
	side := S(sidebarW)

	// widgets the Hawkline layout doesn't use
	m.menuBar.Show(false)
	m.btnTheme.Show(false)
	m.btnGear.Show(false)
	m.tabs.Show(false)
	m.splitH.Show(false)
	m.sessPill.Show(false)

	m.sidebar.Show(true)
	top := m.sidebarTop()
	m.sidebar.SetBounds(Rect{0, top, side, H - top})

	cx := side
	cw := W - side
	headH := S(88)
	m.rPageHead = Rect{cx, 0, cw, headH}
	w.CaptionH = headH
	m.rHeader = Rect{0, 0, W, headH}
	m.rMenu = Rect{cx, headH, cw, 0}

	cs, ch := S(46), S(34)
	m.btnClose.SetBounds(Rect{W - cs, 0, cs, ch})
	m.btnMax.SetBounds(Rect{W - 2*cs, 0, cs, ch})
	m.btnMin.SetBounds(Rect{W - 3*cs, 0, cs, ch})
	for _, b := range []*Button{m.btnClose, m.btnMax, m.btnMin} {
		b.Show(!nativeChrome)
	}

	pad := S(24)
	m.rStatus = Rect{cx, H - S(32), cw, S(32)}
	body := Rect{cx + pad, headH, cw - 2*pad, m.rStatus.Y - S(14) - headH}

	// header actions, right to left
	ay, ah := S(42), S(34)
	right := cx + cw - pad
	place := func(b *Button) {
		bw := b.PreferredWidth()
		if b.IconOnly {
			bw = S(36)
		}
		right -= bw
		b.SetBounds(Rect{right, ay, bw, ah})
		b.Show(true)
		right -= S(8)
	}
	hide := func(bs ...*Button) {
		for _, b := range bs {
			b.Show(false)
		}
	}
	m.btnMore.Show(!nativeMenuBar)
	if !nativeMenuBar {
		place(m.btnMore)
		for _, d := range m.menus {
			d.rect = m.btnMore.R // Alt+letter menus open under the ⋯ button
		}
	}

	files := m.page == pageFiles
	m.local.show(files)
	m.remote.show(files)
	m.splitV.Show(files)
	m.queueView.Show(m.page == pageTransfers)
	m.logView.Show(m.page == pageLog)
	for _, b := range m.qBtns {
		b.Show(false)
	}
	hide(m.btnCopyLog, m.btnClearLog)
	m.syncToggle.Show(false)
	m.btnDisc.Show(false)
	m.btnNewConn.Show(false)

	switch m.page {
	case pageFiles:
		showQC := !m.connected() || m.qcMode
		if m.connected() {
			place(m.btnDisc)
			if !m.qcMode {
				place(m.btnNewConn)
				m.btnNewConn.Show(true)
			}
			m.syncToggle.Show(true)
			right -= S(4)
			m.syncToggle.SetBounds(Rect{right - S(44), ay, S(44), ah})
		}
		y := body.Y
		if showQC {
			m.rQC = Rect{body.X, y, body.W, S(58)}
			m.layoutQC()
			m.btnDisc.Show(m.connected())
			m.btnNewConn.Show(false)
			m.sessPill.Show(false)
			m.syncToggle.Show(m.connected())
			y += m.rQC.H + S(14)
		} else {
			m.rQC = Rect{}
			for _, tb := range []*TextBox{m.qcHost, m.qcUser, m.qcPass, m.qcPort} {
				tb.Show(false)
			}
			hide(m.qcProto, m.qcConnect, m.qcSites)
		}
		m.rPanes = Rect{body.X, y, body.W, body.Y + body.H - y}
		gap := S(12)
		lw := int(float64(m.rPanes.W-gap) * m.S.Window.PaneSplit)
		m.local.layout(Rect{m.rPanes.X, m.rPanes.Y, lw, m.rPanes.H})
		m.remote.layout(Rect{m.rPanes.X + lw + gap, m.rPanes.Y, m.rPanes.W - lw - gap, m.rPanes.H})
		m.splitV.SetBounds(Rect{m.rPanes.X + lw, m.rPanes.Y, gap, m.rPanes.H})
		m.rBottom = Rect{}
	default:
		m.rQC = Rect{}
		for _, tb := range []*TextBox{m.qcHost, m.qcUser, m.qcPass, m.qcPort} {
			tb.Show(false)
		}
		hide(m.qcProto, m.qcConnect, m.qcSites)
		if m.page == pageTransfers {
			for i := len(m.qBtns) - 1; i >= 0; i-- {
				place(m.qBtns[i])
			}
		} else {
			place(m.btnClearLog)
			place(m.btnCopyLog)
		}
		m.rBottom = body
		inner := Rect{body.X + 1, body.Y + 1, body.W - 2, body.H - 2}
		m.queueView.SetBounds(inner)
		m.logView.SetBounds(inner)
		m.rPanes = Rect{}
	}
	w.Invalidate()
}

// ---------------------------------------------------------------- painting

func (m *MainWindow) paintHawkline(c *Canvas) {
	p := c.P
	w := m.w
	S := w.S
	side := S(sidebarW)

	// sidebar background and logo
	c.FillRect(Rect{0, 0, side, w.h}, p.Side)
	ly := S(22)
	if nativeChrome {
		ly += S(26)
	}
	ls := S(34)
	drawLogo(c, S(22), ly, ls, p.SideHi)
	c.Text("PortHawk", w.F.H1, p.SideText, Rect{S(22) + ls + S(10), ly - S(2), side - ls - S(40), ls + S(4)}, AlignLeft)

	// page header
	h := m.rPageHead
	title, sub := m.pageTitle()
	tx := h.X + S(24)
	tw := h.W - S(48)
	for _, b := range []*Button{m.btnMore, m.btnDisc, m.btnNewConn, m.btnCopyLog, m.btnClearLog} {
		if b.IsVisible() && b.R.X-S(16)-tx < tw {
			tw = b.R.X - S(16) - tx
		}
	}
	for _, b := range m.qBtns {
		if b.IsVisible() && b.R.X-S(16)-tx < tw {
			tw = b.R.X - S(16) - tx
		}
	}
	if m.syncToggle.IsVisible() {
		lbl := "Sync browsing"
		lw := w.F.BodySemi.Measure(lbl)
		sr := m.syncToggle.R
		c.Text(lbl, w.F.BodySemi, p.Text, Rect{sr.X - lw - S(10), sr.Y, lw + S(4), sr.H}, AlignLeft)
		if sr.X-lw-S(26)-tx < tw {
			tw = sr.X - lw - S(26) - tx
		}
	}
	c.Text(title, w.F.H1, p.TitleText, Rect{tx, S(24), tw, S(34)}, AlignLeft)
	if m.page == pageFiles && m.connected() {
		col, state := p.Success, "Connected"
		if m.connecting {
			col, state = p.Warning, "Connecting…"
		}
		drawStatusDot(c, tx+S(5), S(66), col)
		c.TextPath(state+" • "+m.sess.fs.Description(), w.F.Body, p.Text2, Rect{tx + S(16), S(56), tw - S(16), S(22)})
	} else {
		c.Text(sub, w.F.Body, p.Text2, Rect{tx, S(56), tw, S(22)}, AlignLeft)
	}

	switch m.page {
	case pageFiles:
		if m.qcHost.IsVisible() {
			r := m.rQC
			c.FillRound(r, c.S(14), p.Surface)
			c.StrokeRound(r, c.S(14), p.Border, 1)
			lab := func(tb *TextBox, s string) {
				lw := w.F.Label.Measure(s) + S(10)
				c.Text(s, w.F.Label, p.Text, Rect{tb.R.X - lw, r.Y, lw, r.H}, AlignLeft)
			}
			lab(m.qcHost, "Host")
			lab(m.qcUser, "Username")
			lab(m.qcPass, "Password")
			lab(m.qcPort, "Port")
		}
		m.local.paint(c)
		m.remote.paint(c)
	default:
		b := m.rBottom
		c.FillRound(b, c.S(14), p.Surface)
		c.StrokeRound(b, c.S(14), p.Border, 1)
		if m.page == pageTransfers && m.q.Stats().Total == 0 {
			r := Rect{b.X, b.Y + b.H/2 - S(60), b.W, S(120)}
			c.Glyph(icTransfer, w.F.IconBig, p.Text3, Rect{r.X, r.Y, r.W, S(40)})
			c.Text("No transfers yet", w.F.Title, p.Text, Rect{r.X, r.Y + S(44), r.W, S(28)}, AlignCenter)
			c.Text("Drag files between the panes on the Files page, or right-click and choose Upload or Download.", w.F.Body, p.Text2,
				Rect{r.X + S(40), r.Y + S(74), r.W - S(80), S(22)}, AlignCenter)
		}
	}
	m.paintStatus(c)
}

func (m *MainWindow) pageTitle() (string, string) {
	switch m.page {
	case pageTransfers:
		st := m.q.Stats()
		if st.Total == 0 {
			return "Transfers", "Uploads and downloads appear here"
		}
		s := fmt.Sprintf("%d in the queue", st.Total)
		if st.Active > 0 {
			s += fmt.Sprintf(" • %d active", st.Active)
		}
		if st.Speed > 0 {
			s += " • " + core.FormatSpeed(st.Speed)
		}
		if st.Failed > 0 {
			s += fmt.Sprintf(" • %d failed", st.Failed)
		}
		return "Transfers", s
	case pageLog:
		return "Activity log", "Connections, commands and transfers, with passwords hidden"
	}
	if m.connected() {
		return "Files", ""
	}
	return "Files", "Connect to a server to see its files next to yours"
}

// ---------------------------------------------------------------- sidebar

type sideKind int

const (
	sidePrimary sideKind = iota
	sideSearch
	sideNav
	sideHeading
	sideSite
	sideEmpty
	sideCard
	sideButton
)

type sideItem struct {
	kind     sideKind
	r        Rect
	icon     rune
	label    string
	sub      string
	hint     string
	badge    string
	selected bool
	action   func()
	addR     Rect // the "+" on the Sites heading
	addFn    func()
}

// sidebar is the Hawkline navigation column. It rebuilds its items from the
// window's state every time it paints, so it always matches the session,
// queue and saved sites.
type sidebar struct {
	Base
	m      *MainWindow
	items  []sideItem
	hover  int
	addHov bool
	press  int
}

func newSidebar(m *MainWindow) *sidebar {
	return &sidebar{Base: Base{W: m.w}, m: m, hover: -1, press: -1}
}

func (sb *sidebar) build() {
	m := sb.m
	w := sb.W
	S := w.S
	r := sb.R
	x, iw := r.X+S(16), r.W-S(32)
	y := r.Y
	sb.items = sb.items[:0]
	add := func(it sideItem, h int) {
		it.r = Rect{x, y, iw, h}
		sb.items = append(sb.items, it)
		y += h
	}

	newLabel := "New connection"
	if m.connected() {
		newLabel = "Quick Connect"
	}
	add(sideItem{kind: sidePrimary, icon: icAdd, label: newLabel, action: m.newConnectionFromSidebar}, S(42))
	y += S(10)
	add(sideItem{kind: sideSearch, icon: icSearch, label: "Search sites", hint: shortcutLabel("Ctrl+S"), action: m.openSiteManager}, S(38))
	y += S(14)

	st := m.q.Stats()
	qBadge := ""
	if st.Active > 0 {
		qBadge = fmt.Sprintf("%d", st.Active)
	} else if st.Failed > 0 {
		qBadge = "!"
	}
	for _, n := range []struct {
		pg    int
		icon  rune
		label string
		badge string
	}{
		{pageFiles, icFolder, "Files", ""},
		{pageTransfers, icTransfer, "Transfers", qBadge},
		{pageLog, icList, "Activity log", ""},
	} {
		pg := n.pg
		add(sideItem{kind: sideNav, icon: n.icon, label: n.label, badge: n.badge, selected: m.page == pg, action: func() { m.setPage(pg) }}, S(42))
		y += S(4)
	}

	// bottom block: connection card, interface, theme, settings
	bottomH := S(84) + S(8) + 3*S(40)
	bottomY := r.Y + r.H - S(14) - bottomH

	y += S(14)
	add(sideItem{kind: sideHeading, label: "SITES", addFn: func() { m.openSiteManager() }}, S(28))
	sb.items[len(sb.items)-1].addR = Rect{x + iw - S(28), sb.items[len(sb.items)-1].r.Y, S(28), S(28)}
	if len(m.sites.Sites) == 0 {
		add(sideItem{kind: sideEmpty, label: "No saved sites yet"}, S(34))
	}
	for i := range m.sites.Sites {
		if y+S(48) > bottomY-S(8) {
			break
		}
		s := &m.sites.Sites[i]
		host := s.Host
		cur := m.connected() && m.sess.site != nil && m.sess.site.ID == s.ID
		add(sideItem{kind: sideSite, icon: icServer, label: s.Name, sub: host, selected: cur, action: func() { m.page = pageFiles; m.connectSite(s) }}, S(46))
	}

	y = bottomY
	add(sideItem{kind: sideCard}, S(84))
	y += S(8)
	ifaceLabel := "Classic interface"
	add(sideItem{kind: sideButton, icon: icSliders, label: ifaceLabel, action: func() { m.setInterface("classic") }}, S(40))
	themeIcon, themeLabel := icMoon, "Dark mode"
	if m.app.pal.Dark {
		themeIcon, themeLabel = icSun, "Light mode"
	}
	add(sideItem{kind: sideButton, icon: themeIcon, label: themeLabel, action: m.toggleTheme}, S(40))
	add(sideItem{kind: sideButton, icon: icSettings, label: "Settings", hint: shortcutLabel("Ctrl+,"), action: m.openSettings}, S(40))
}

// shortcutLabel shows a Windows shortcut in the platform's own form.
func shortcutLabel(s string) string {
	if nativeMenuBar {
		return macShortcutLabel(s)
	}
	return s
}

func (sb *sidebar) itemAt(x, y int) int {
	for i, it := range sb.items {
		if it.action != nil && it.r.Contains(x, y) {
			return i
		}
	}
	return -1
}

func (sb *sidebar) OnMouse(e *MouseEvent) bool {
	switch e.Kind {
	case MouseMove:
		h := sb.itemAt(e.X, e.Y)
		add := false
		for _, it := range sb.items {
			if it.addFn != nil && it.addR.Contains(e.X, e.Y) {
				add = true
			}
		}
		if h != sb.hover || add != sb.addHov {
			sb.hover, sb.addHov = h, add
			sb.W.Invalidate()
		}
	case MouseLeave:
		sb.hover, sb.addHov, sb.press = -1, false, -1
		sb.W.Invalidate()
	case MouseDown:
		sb.press = sb.itemAt(e.X, e.Y)
		sb.W.Invalidate()
	case MouseUp:
		for _, it := range sb.items {
			if it.addFn != nil && it.addR.Contains(e.X, e.Y) {
				sb.press = -1
				sb.m.app.Post(it.addFn)
				return true
			}
		}
		i := sb.itemAt(e.X, e.Y)
		if i >= 0 && i == sb.press {
			sb.m.app.Post(sb.items[i].action)
		}
		sb.press = -1
		sb.W.Invalidate()
	case MouseRightDown:
		// right-click a saved site: connect or manage it
		i := sb.itemAt(e.X, e.Y)
		if i >= 0 && sb.items[i].kind == sideSite {
			it := sb.items[i]
			sx, sy := sb.W.ScreenPos(e.X, e.Y)
			sb.m.app.ShowMenu(sb.W, []MenuItem{
				{Label: "Connect", Icon: icPlay, Action: it.action},
				{Label: "Site Manager…", Icon: icServer, Action: sb.m.openSiteManager},
			}, sx, sy, 0, nil)
		}
	}
	return true
}

func (sb *sidebar) Cursor(x, y int) int {
	if sb.itemAt(x, y) >= 0 {
		return IDC_HAND
	}
	for _, it := range sb.items {
		if it.addFn != nil && it.addR.Contains(x, y) {
			return IDC_HAND
		}
	}
	return IDC_ARROW
}

func (sb *sidebar) Paint(c *Canvas) {
	sb.build()
	p := c.P
	m := sb.m
	w := sb.W
	S := w.S
	for i, it := range sb.items {
		r := it.r
		hov := i == sb.hover
		switch it.kind {
		case sidePrimary:
			bg := p.Accent
			if hov {
				bg = p.AccentHover
			}
			c.FillRound(r, c.S(10), bg)
			c.Glyph(it.icon, w.F.Icon, p.AccentText, Rect{r.X + S(12), r.Y, S(24), r.H})
			c.Text(it.label, w.F.BodySemi, p.AccentText, Rect{r.X + S(42), r.Y, r.W - S(50), r.H}, AlignLeft)
		case sideSearch:
			bg := p.SideCard
			if hov {
				bg = p.SideSel
			}
			c.FillRound(r, c.S(10), bg)
			c.Glyph(it.icon, w.F.Icon, p.SideMuted, Rect{r.X + S(10), r.Y, S(24), r.H})
			hw := w.F.Small.Measure(it.hint)
			c.Text(it.hint, w.F.Small, p.SideMuted, Rect{r.X + r.W - hw - S(12), r.Y, hw + S(2), r.H}, AlignLeft)
			c.Text(it.label, w.F.Body, p.SideMuted, Rect{r.X + S(40), r.Y, r.W - hw - S(60), r.H}, AlignLeft)
		case sideNav, sideSite, sideButton:
			if it.selected {
				c.FillRound(r, c.S(10), p.SideSel)
			} else if hov {
				c.FillRound(r, c.S(10), p.SideHover)
			}
			fg, ic := p.SideMuted, p.SideMuted
			f := w.F.Body
			if it.selected {
				fg, ic, f = p.SideText, p.SideHi, w.F.BodySemi
			} else if hov {
				fg = p.SideText
			}
			c.Glyph(it.icon, w.F.Icon, ic, Rect{r.X + S(10), r.Y, S(26), r.H})
			right := r.X + r.W - S(10)
			if it.badge != "" {
				bw := max(S(22), w.F.Tiny.Measure(it.badge)+S(12))
				br := Rect{right - bw, r.Y + (r.H-S(20))/2, bw, S(20)}
				c.FillRound(br, c.S(10), p.Accent)
				c.Text(it.badge, w.F.Tiny, p.AccentText, br, AlignCenter)
				right = br.X - S(6)
			} else if it.hint != "" {
				hw := w.F.Small.Measure(it.hint)
				c.Text(it.hint, w.F.Small, p.SideMuted, Rect{right - hw, r.Y, hw + S(2), r.H}, AlignLeft)
				right -= hw + S(6)
			}
			tx := r.X + S(44)
			if it.sub != "" {
				c.Text(it.label, f, fg, Rect{tx, r.Y + S(4), right - tx, S(20)}, AlignLeft)
				c.Text(it.sub, w.F.Small, p.SideMuted, Rect{tx, r.Y + S(23), right - tx, S(18)}, AlignLeft)
			} else {
				c.Text(it.label, f, fg, Rect{tx, r.Y, right - tx, r.H}, AlignLeft)
			}
		case sideHeading:
			c.Text(it.label, w.F.Tiny, p.SideMuted, Rect{r.X + S(14), r.Y, r.W - S(50), r.H}, AlignLeft)
			ar := it.addR
			if sb.addHov {
				c.FillRound(ar, c.S(8), p.SideHover)
			}
			c.Glyph(icAdd, w.F.IconSmall, ifc(sb.addHov, p.SideText, p.SideMuted), ar)
		case sideEmpty:
			c.Text(it.label, w.F.Small, p.SideMuted, Rect{r.X + S(14), r.Y, r.W - S(14), r.H}, AlignLeft)
		case sideCard:
			c.FillRound(r, c.S(14), p.SideCard)
			st := m.q.Stats()
			col, head, detail := p.SideMuted, "Not connected", "Pick a saved site or start a new connection"
			if m.connected() {
				col, head = p.SideHi, "Connected"
				if m.connecting {
					col, head = p.Warning, "Connecting…"
				}
				detail = m.sess.label
			}
			drawStatusDot(c, r.X+S(19), r.Y+S(22), col)
			c.Text(head, w.F.BodySemi, p.SideText, Rect{r.X + S(32), r.Y + S(10), r.W - S(44), S(24)}, AlignLeft)
			if st.Active > 0 || st.Queued > 0 {
				detail = fmt.Sprintf("%d active, %d queued", st.Active, st.Queued)
				if st.Speed > 0 {
					detail += " • " + core.FormatSpeed(st.Speed)
				}
				tr := Rect{r.X + S(14), r.Y + r.H - S(18), r.W - S(28), S(4)}
				c.FillRound(tr, c.S(2), p.SideSel)
				if st.Bytes > 0 {
					f := float64(st.BytesDone) / float64(st.Bytes)
					c.FillRound(Rect{tr.X, tr.Y, max(S(4), int(float64(tr.W)*min(1, f))), tr.H}, c.S(2), p.SideHi)
				}
			}
			c.TextWrap(detail, w.F.Small, p.SideMuted, Rect{r.X + S(14), r.Y + S(36), r.W - S(28), S(36)})
		}
	}
}

func (m *MainWindow) newConnectionFromSidebar() {
	if m.page != pageFiles {
		m.page = pageFiles
	}
	m.focusQuickConnect()
}
