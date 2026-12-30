package dev.jk.brauzer

import android.app.AlertDialog
import android.content.Context
import android.content.res.ColorStateList
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Canvas
import android.graphics.Matrix
import android.net.Uri
import android.text.InputType
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import androidx.recyclerview.widget.GridLayoutManager
import androidx.recyclerview.widget.ItemTouchHelper
import androidx.recyclerview.widget.RecyclerView
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import kotlin.math.abs

// ======================================================================
//  Priekšskatījumi
// ======================================================================

private fun BrowserActivity.thumbFile(t: Tab) = File(filesDir, "thumbs/${t.base.key}/${t.uid}.jpg")

/** Nofotografē redzamo lapas daļu (samazinātu) ciļņu režģim. */
fun BrowserActivity.captureThumb(t: Tab) {
    val w = t.web ?: return
    if (w.width == 0 || w.height == 0) return
    if (isInternal(t.url)) { t.thumb = null; return }
    runCatching {
        val scale = 0.36f
        val bmp = Bitmap.createBitmap((w.width * scale).toInt(), (w.height * scale).toInt(), Bitmap.Config.RGB_565)
        val c = Canvas(bmp)
        c.scale(scale, scale)
        c.translate(-w.scrollX.toFloat(), -w.scrollY.toFloat())
        w.draw(c)
        t.thumb = bmp
        if (!t.incognito) {
            val f = thumbFile(t)
            Thread { runCatching { f.parentFile?.mkdirs(); f.outputStream().use { bmp.compress(Bitmap.CompressFormat.JPEG, 70, it) } } }.start()
        }
    }
}

fun BrowserActivity.dropThumb(t: Tab) {
    t.thumb = null
    runCatching { thumbFile(t).delete() }
}

internal fun BrowserActivity.thumbOf(t: Tab): Bitmap? {
    if (t.thumb == null && !t.incognito && !isInternal(t.url)) {
        val f = thumbFile(t)
        if (f.exists()) t.thumb = runCatching { BitmapFactory.decodeFile(f.path) }.getOrNull()
    }
    return t.thumb
}

// ======================================================================
//  Grupas (saglabājas režīma DB kā JSON)
// ======================================================================

fun BrowserActivity.loadGroups(m: Mode) {
    val map = groups[m]!!
    map.clear()
    runCatching {
        val a = JSONArray(store(m).loadGroups() ?: return)
        for (i in 0 until a.length()) {
            val o = a.getJSONObject(i)
            map[o.getString("id")] = TabGroup(o.getString("id"), o.optString("name", tr("Grupa")), o.optInt("color", TabGroup.COLORS[0]))
        }
    }
}

fun BrowserActivity.saveGroups(m: Mode) {
    val used = tabs[m]!!.mapNotNull { it.group }.toSet()
    groups[m]!!.keys.retainAll(used)
    val a = JSONArray()
    groups[m]!!.values.forEach { g -> a.put(JSONObject().put("id", g.id).put("name", g.name).put("color", g.color)) }
    store(m).saveGroups(a.toString())
}

private fun BrowserActivity.newGroup(): TabGroup {
    val gs = groups[mode]!!
    val color = TabGroup.COLORS.firstOrNull { c -> gs.values.none { it.color == c } } ?: TabGroup.COLORS[gs.size % TabGroup.COLORS.size]
    var n = gs.size + 1
    while (gs.values.any { it.name == "Grupa $n" }) n++
    return TabGroup(java.util.UUID.randomUUID().toString().take(8), "Grupa $n", color).also { gs[it.id] = it }
}

/** Pārvieto cilni tieši aiz pēdējās grupas cilnes (lai grupa paliek kopā). */
private fun BrowserActivity.joinGroup(t: Tab, g: TabGroup) {
    val list = tabs[mode]!!
    t.group = g.id
    val at = list.indexOf(t)
    list.remove(t)
    val last = list.indexOfLast { it.group == g.id }
    list.add(if (last >= 0) last + 1 else at.coerceIn(0, list.size), t) // jauna grupa paliek cilnes vietā
}

// ======================================================================
//  «Atsaukt» – tikko aizvērtās cilnes (līdz 5, kamēr ciļņu lapa atvērta)
// ======================================================================

internal class ClosedTab(val tab: Tab, val index: Int, val group: TabGroup?, val archived: Boolean, val thumb: Bitmap?)
internal val closedTabs = ArrayList<ClosedTab>()
internal var keepUndo = false
private const val UNDO_MAX = 5

/** Aizver ar iespēju atsaukt. Inkognito cilnes neatceras – tām pēc aizvēršanas nekas nedrīkst palikt. */
private fun BrowserActivity.closeUndoable(t: Tab) {
    val arch = archive[t.base]!!
    val inArch = t in arch
    if (t.incognito) { closeTab(t); return }
    val c = ClosedTab(t, (if (inArch) arch else tabs[t.base]!!).indexOf(t), t.group?.let { groups[t.base]!![it] }, inArch, thumbOf(t))
    sleepTab(t)
    if (inArch) { arch.remove(t); dropThumb(t); saveTabs(t.base) } else closeTab(t)
    closedTabs += c
    while (closedTabs.size > UNDO_MAX) closedTabs.removeAt(0)
}

private fun BrowserActivity.undoClose() {
    val c = closedTabs.removeLastOrNull() ?: return
    val t = c.tab
    val list = if (c.archived) archive[t.base]!! else tabs[t.base]!!
    t.group = c.group?.id
    c.group?.let { groups[t.base]!!.putIfAbsent(it.id, it) }
    list.add(c.index.coerceIn(0, list.size), t)
    t.thumb = c.thumb
    c.thumb?.let { b -> val f = thumbFile(t); Thread { runCatching { f.parentFile?.mkdirs(); f.outputStream().use { b.compress(Bitmap.CompressFormat.JPEG, 70, it) } } }.start() }
    updateBar(); saveTabs(t.base)
}

/** Krāsa un uzraksts virs kartītes, velkot uz sāniem: sārta – aizvērt, zilgana – arhīvs */
private class SwipeTint(val color: Int, val text: String, val sp: Float) : android.graphics.drawable.Drawable() {
    private val fill = android.graphics.Paint().apply { color = withAlpha(this@SwipeTint.color, 0x99) }
    private val txt = android.graphics.Paint(android.graphics.Paint.ANTI_ALIAS_FLAG).apply {
        color = 0xFFFFFFFF.toInt(); textSize = sp; textAlign = android.graphics.Paint.Align.CENTER; isFakeBoldText = true
    }
    override fun draw(c: Canvas) {
        c.drawRect(bounds, fill)
        c.drawText(text, bounds.exactCenterX(), bounds.exactCenterY() + sp / 3, txt)
    }
    override fun setAlpha(a: Int) {}
    override fun setColorFilter(f: android.graphics.ColorFilter?) {}
    @Deprecated("Deprecated in Java") override fun getOpacity() = android.graphics.PixelFormat.TRANSLUCENT
}

// ======================================================================
//  Ciļņu režģis
// ======================================================================

private sealed class Entry {
    class TabE(val tab: Tab) : Entry()
    class GroupE(val group: TabGroup, val tabs: List<Tab>) : Entry()
}

/** ImageView, kas rāda attēla augšdaļu (lapas sākumu), aizpildot visu platumu. */
private class TopCropImageView(ctx: Context) : ImageView(ctx) {
    init { scaleType = ScaleType.MATRIX }
    override fun setFrame(l: Int, t: Int, r: Int, b: Int): Boolean {
        val changed = super.setFrame(l, t, r, b)
        val d = drawable ?: return changed
        val s = (r - l).toFloat() / d.intrinsicWidth.coerceAtLeast(1)
        imageMatrix = Matrix().apply { setScale(s, s) }
        return changed
    }
    override fun setImageBitmap(bm: Bitmap?) { super.setImageBitmap(bm); requestLayout() }
}

/**
 * Cilnes kā režģis ar priekšskatījumiem. Turēt + vilkt = mainīt secību;
 * uzvilkt uz citas cilnes vidus = izveidot grupu / pievienot grupai; turēt nepārvietojot = izvēlne;
 * pavilkt pa labi = aizvērt, pa kreisi = arhivēt (arhīvā – izņemt no arhīva). Piespraustās vienmēr augšā.
 */
fun BrowserActivity.openTabs(showIncognito: Boolean = cur?.incognito == true, groupId: String? = null, archived: Boolean = false, scroll: android.os.Parcelable? = null) {
    popup?.dismiss()
    address.clearFocus()
    cur?.let { captureThumb(it) }
    val p = Palette.of(mode, showIncognito, isDark())
    val all = tabs[mode]!!
    val group = groupId?.let { groups[mode]!![it] }
    if (groupId != null && group == null) { openTabs(showIncognito); return }

    fun buildEntries(): MutableList<Entry> {
        val out = ArrayList<Entry>()
        val seen = HashSet<String>()
        if (archived) return archive[mode]!!.mapTo(out) { Entry.TabE(it) }
        all.filter { it.incognito == showIncognito }.forEach { t ->
            if (group != null) { if (t.group == group.id) out += Entry.TabE(t); return@forEach }
            val g = t.group?.let { groups[mode]!![it] }
            if (g == null) out += Entry.TabE(t)
            else if (seen.add(g.id)) out += Entry.GroupE(g, all.filter { it.group == g.id && it.incognito == showIncognito })
        }
        out.sortBy { if (it is Entry.TabE && it.tab.pinned) 0 else 1 } // stabila kārtošana
        return out
    }
    val entries = buildEntries()

    val body = column()
    val nN = all.count { !it.incognito }
    val nI = all.count { it.incognito }
    // Pārslēgs parādās tikai tad, ja ir atvērtas inkognito cilnes
    if (group == null && !archived && nI > 0) {
        val toggle = row().apply { setPadding(dp(12), dp(10), dp(12), dp(4)); gravity = Gravity.CENTER_VERTICAL }
        fun pill(icon: Int?, text: String, active: Boolean, onClick: () -> Unit) = row().apply {
            gravity = Gravity.CENTER
            setPadding(dp(14), dp(7), dp(16), dp(7))
            background = if (active) rounded(p.accent, dp(18).toFloat()) else rounded(0, dp(18).toFloat(), 1, p.divider)
            if (icon != null) addView(ImageView(context).apply { setImageResource(icon); imageTintList = ColorStateList.valueOf(if (active) p.bar else p.text) },
                LinearLayout.LayoutParams(dp(18), dp(18)).apply { rightMargin = dp(6) })
            addView(label(text, if (active) p.bar else p.text, 14f, bold = true))
            setOnClickListener { onClick() }
        }
        toggle.addView(pill(null, "Cilnes $nN", !showIncognito) { if (showIncognito) openTabs(false) })
        toggle.addView(View(this), LinearLayout.LayoutParams(dp(8), 1))
        toggle.addView(pill(R.drawable.ic_incognito, "$nI", showIncognito) { if (!showIncognito) openTabs(true) })
        body.addView(toggle)
    }
    if (entries.isEmpty()) body.addView(label(if (archived) tr("Arhīvs ir tukšs.") else if (showIncognito) tr("Nav atvērtu inkognito cilņu.\nInkognito nesaglabā vēsturi, sīkdatnes un paroles.") else tr("Nav atvērtu cilņu."),
        p.dim, 14f, lines = 0).apply { gravity = Gravity.CENTER; setPadding(dp(16), dp(40), dp(16), dp(40)) })

    val rv = RecyclerView(this).apply {
        layoutManager = GridLayoutManager(context, if (resources.configuration.screenWidthDp >= 600) 3 else 2)
        setPadding(dp(8), dp(6), dp(8), dp(90))
        clipToPadding = false
    }
    val cols = if (resources.configuration.screenWidthDp >= 600) 3 else 2
    val cardW = (resources.displayMetrics.widthPixels - dp(16)) / cols - dp(12)

    lateinit var adapter: RecyclerView.Adapter<RecyclerView.ViewHolder>
    fun refresh() { openTabs(showIncognito, groupId, archived, rv.layoutManager?.onSaveInstanceState()) }
    fun refreshOrClose() { if (archived || tabs[mode]!!.any { it.incognito == showIncognito }) refresh() else closePanel() }
    fun closeIt(t: Tab) { closeUndoable(t); refreshOrClose() }

    fun tabCard(t: Tab): View {
        val isCur = t === cur
        val card = column().apply {
            background = rounded(p.field, dp(14).toFloat(), if (isCur) dp(2) else 1, if (isCur) p.accent else p.divider)
            clipToOutline = true
            setPadding(if (isCur) dp(2) else 1, if (isCur) dp(2) else 1, if (isCur) dp(2) else 1, if (isCur) dp(2) else 1)
        }
        val head = row().apply { setPadding(dp(8), dp(4), 0, dp(4)); gravity = Gravity.CENTER_VERTICAL }
        val host = Uri.parse(t.url).host?.removePrefix("www.") ?: ""
        val letter = (if (isInternal(t.url)) "+" else host.firstOrNull()?.uppercase() ?: "•")
        head.addView(label(letter, 0xFFFFFFFF.toInt(), 10f, bold = true).apply {
            gravity = Gravity.CENTER
            background = rounded(t.group?.let { groups[mode]!![it]?.color } ?: p.accent, dp(9).toFloat())
        }, LinearLayout.LayoutParams(dp(18), dp(18)).apply { rightMargin = dp(6) })
        head.addView(label(t.title.ifBlank { if (isInternal(t.url)) tr("Jauna cilne") else host }, p.text, 12.5f, bold = isCur), lp(0, -2, 1f))
        if (t.pinned) head.addView(iconView(R.drawable.ic_pin, p.accent, 32, 8).apply { contentDescription = tr("Piesprausta"); isClickable = false })
        else head.addView(iconView(R.drawable.ic_close, p.dim, 32, 9).apply {
            contentDescription = tr("Aizvērt cilni")
            setOnClickListener { closeIt(t) }
        })
        card.addView(head)
        val frame = FrameLayout(this).apply { setBackgroundColor(if (p.dark) 0xFF2A2D33.toInt() else 0xFFF1F3F6.toInt()) }
        val th = thumbOf(t)
        if (th != null) frame.addView(TopCropImageView(this).apply { setImageBitmap(th) }, FrameLayout.LayoutParams(-1, -1))
        else frame.addView(label(if (isInternal(t.url)) tr("Jauna cilne") else host, p.dim, 13f, lines = 2).apply { gravity = Gravity.CENTER },
            FrameLayout.LayoutParams(-1, -1))
        card.addView(frame, lp(-1, (cardW * 1.15f).toInt()))
        return card
    }

    fun groupCard(e: Entry.GroupE): View {
        val g = e.group
        val card = column().apply {
            background = rounded(p.field, dp(14).toFloat(), dp(2), g.color)
            clipToOutline = true
            setPadding(dp(2), dp(2), dp(2), dp(2))
        }
        val head = row().apply { setPadding(dp(8), dp(6), dp(8), dp(6)); gravity = Gravity.CENTER_VERTICAL }
        head.addView(View(this).apply { background = rounded(g.color, dp(5).toFloat()) }, LinearLayout.LayoutParams(dp(10), dp(10)).apply { rightMargin = dp(8) })
        head.addView(label(g.name, p.text, 12.5f, bold = true), lp(0, -2, 1f))
        head.addView(label("${e.tabs.size}", g.color, 12.5f, bold = true))
        card.addView(head)
        // 2x2 mini priekšskatījumi
        val grid = column()
        val h = (cardW * 1.15f).toInt()
        for (r in 0 until 2) {
            val rowV = row()
            for (c in 0 until 2) {
                val t = e.tabs.getOrNull(r * 2 + c)
                val cell = FrameLayout(this).apply { setBackgroundColor(if (p.dark) 0xFF2A2D33.toInt() else 0xFFF1F3F6.toInt()) }
                if (t != null) {
                    val th = thumbOf(t)
                    if (th != null) cell.addView(TopCropImageView(this).apply { setImageBitmap(th) }, FrameLayout.LayoutParams(-1, -1))
                    else cell.addView(label(Uri.parse(t.url).host?.removePrefix("www.")?.take(12) ?: "+", p.dim, 10f).apply { gravity = Gravity.CENTER }, FrameLayout.LayoutParams(-1, -1))
                }
                rowV.addView(cell, LinearLayout.LayoutParams(0, h / 2 - dp(2), 1f).apply { setMargins(dp(2), dp(2), dp(2), dp(2)) })
            }
            grid.addView(rowV)
        }
        card.addView(grid)
        return card
    }

    fun showEntryMenu(e: Entry) {
        when (e) {
            is Entry.TabE -> {
                val t = e.tab
                val gs = groups[mode]!!.values.filter { it.id != t.group }
                val items = ArrayList<Pair<String, () -> Unit>>()
                if (archived) {
                    items += tr("Izņemt no arhīva") to { unarchiveTab(t); refresh() }
                    items += tr("Aizvērt cilni") to { closeIt(t) }
                    AlertDialog.Builder(this, dialogTheme()).setTitle(t.title.ifBlank { tr("Cilne") })
                        .setItems(items.map { it.first }.toTypedArray()) { _, i -> items[i].second() }.show()
                    return
                }
                items += (if (t.pinned) tr("Atspraust") else tr("Piespraust")) to {
                    val list = tabs[mode]!!
                    t.pinned = !t.pinned; t.group = null
                    list.remove(t); list.add(list.indexOfLast { it.pinned } + 1, t)
                    saveTabs(mode); refreshOrClose()
                }
                if (!t.pinned) {
                items += tr("Jauna grupa ar šo cilni") to { val g = newGroup(); joinGroup(t, g); saveTabs(mode); renameGroup(g) { refresh() } }
                gs.forEach { g -> items += tr("Pievienot grupai \"{0}\"", g.name) to { joinGroup(t, g); saveTabs(mode); refresh() } }
                if (t.group != null) items += tr("Izņemt no grupas") to {
                    val gid = t.group; t.group = null
                    val list = tabs[mode]!!; list.remove(t); list.add((list.indexOfLast { it.group == gid } + 1).coerceAtLeast(0), t)
                    saveTabs(mode); refresh()
                }
                }
                if (!t.incognito) items += tr("Arhivēt cilni") to { archiveTab(t); refreshOrClose() }
                items += tr("Aizvērt cilni") to { closeIt(t) }
                AlertDialog.Builder(this, dialogTheme()).setTitle(t.title.ifBlank { tr("Cilne") })
                    .setItems(items.map { it.first }.toTypedArray()) { _, i -> items[i].second() }.show()
            }
            is Entry.GroupE -> {
                val g = e.group
                val items = listOf<Pair<String, () -> Unit>>(
                    tr("Atvērt grupu") to { openTabs(showIncognito, g.id) },
                    tr("Pārdēvēt") to { renameGroup(g) { refresh() } },
                    tr("Mainīt krāsu") to { g.color = TabGroup.COLORS[(TabGroup.COLORS.indexOf(g.color) + 1) % TabGroup.COLORS.size]; saveTabs(mode); refresh() },
                    tr("Atgrupēt") to { tabs[mode]!!.filter { it.group == g.id }.forEach { it.group = null }; saveTabs(mode); refresh() },
                    tr("Aizvērt grupas cilnes ({0})", e.tabs.size) to {
                        confirm(tr("Aizvērt visas grupas \"{0}\" cilnes?", g.name)) {
                            e.tabs.toList().forEach { closeUndoable(it) }
                            refreshOrClose()
                        }
                    },
                )
                AlertDialog.Builder(this, dialogTheme()).setTitle(g.name)
                    .setItems(items.map { it.first }.toTypedArray()) { _, i -> items[i].second() }.show()
            }
        }
    }

    adapter = object : RecyclerView.Adapter<RecyclerView.ViewHolder>() {
        override fun getItemCount() = entries.size
        override fun getItemViewType(position: Int) = position
        override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): RecyclerView.ViewHolder {
            val holder = FrameLayout(parent.context).apply { layoutParams = RecyclerView.LayoutParams(-1, -2) }
            return object : RecyclerView.ViewHolder(holder) {}
        }
        override fun onBindViewHolder(h: RecyclerView.ViewHolder, position: Int) {
            val f = h.itemView as FrameLayout
            f.removeAllViews()
            val e = entries[h.bindingAdapterPosition.takeIf { it >= 0 } ?: position]
            val v = when (e) { is Entry.TabE -> tabCard(e.tab); is Entry.GroupE -> groupCard(e) }
            v.setOnClickListener {
                when (e) {
                    is Entry.TabE -> { closePanel(); if (archived) unarchiveTab(e.tab); showTab(e.tab) }
                    is Entry.GroupE -> openTabs(showIncognito, e.group.id)
                }
            }
            if (archived) v.setOnLongClickListener { showEntryMenu(e); true }
            f.addView(v, FrameLayout.LayoutParams(-1, -2).apply { setMargins(dp(6), dp(6), dp(6), dp(6)) })
        }
    }
    rv.adapter = adapter
    if (scroll != null) rv.layoutManager?.onRestoreInstanceState(scroll)

    // ---- Vilkšana: secība, grupēšana, aizvēršana ----
    var mergeTarget: RecyclerView.ViewHolder? = null
    var moved = false
    var maxShift = 0f
    var dragging = false
    var tinted = 0 // -1 pa kreisi, 1 pa labi
    val swipeAt = dp(20).toFloat() // no šejienes kartīte iekrāsojas un, atlaižot, darbība notiek
    val touch = object : ItemTouchHelper.Callback() {
        override fun getMovementFlags(rv: RecyclerView, vh: RecyclerView.ViewHolder): Int {
            val drag = ItemTouchHelper.UP or ItemTouchHelper.DOWN or ItemTouchHelper.LEFT or ItemTouchHelper.RIGHT
            val t = (entries.getOrNull(vh.bindingAdapterPosition) as? Entry.TabE)?.tab
            val swipe = when { t == null || t.pinned -> 0; t.incognito -> ItemTouchHelper.RIGHT; else -> ItemTouchHelper.LEFT or ItemTouchHelper.RIGHT }
            return makeMovementFlags(if (archived) 0 else drag, swipe)
        }
        override fun isLongPressDragEnabled() = !archived
        override fun getSwipeThreshold(vh: RecyclerView.ViewHolder) = swipeAt / rv.width.coerceAtLeast(1)
        // tikai attālums, nevis ātrums: iekrāsojies = notiks, neiekrāsojies = nekas
        override fun getSwipeEscapeVelocity(defaultValue: Float) = Float.MAX_VALUE
        override fun chooseDropTarget(selected: RecyclerView.ViewHolder, dropTargets: MutableList<RecyclerView.ViewHolder>, curX: Int, curY: Int): RecyclerView.ViewHolder? {
            val cx = curX + selected.itemView.width / 2
            val cy = curY + selected.itemView.height / 2
            // centrs virs citas kartītes vidus = grupēšana, nevis secības maiņa
            val over = dropTargets.firstOrNull { t ->
                val v = t.itemView
                cx > v.left + v.width * 0.25f && cx < v.right - v.width * 0.25f && cy > v.top + v.height * 0.25f && cy < v.bottom - v.height * 0.25f
            }
            fun pin(h: RecyclerView.ViewHolder?) = h != null && (entries.getOrNull(h.bindingAdapterPosition) as? Entry.TabE)?.tab?.pinned == true
            val canMerge = group == null && over != null && entries.getOrNull(selected.bindingAdapterPosition) != null && !pin(selected) && !pin(over)
            if (mergeTarget !== over) { mergeTarget?.itemView?.animate()?.scaleX(1f)?.scaleY(1f)?.setDuration(120)?.start(); mergeTarget = null }
            if (canMerge) {
                mergeTarget = over
                over!!.itemView.animate().scaleX(0.9f).scaleY(0.9f).setDuration(120).start()
                return null
            }
            return super.chooseDropTarget(selected, dropTargets, curX, curY)
        }
        override fun onMove(rv: RecyclerView, vh: RecyclerView.ViewHolder, target: RecyclerView.ViewHolder): Boolean {
            val from = vh.bindingAdapterPosition; val to = target.bindingAdapterPosition
            if (from < 0 || to < 0) return false
            fun pin(i: Int) = (entries[i] as? Entry.TabE)?.tab?.pinned == true
            if (pin(from) != pin(to)) return false // piespraustās paliek augšā
            entries.add(to, entries.removeAt(from))
            adapter.notifyItemMoved(from, to)
            moved = true
            return true
        }
        override fun onSwiped(vh: RecyclerView.ViewHolder, direction: Int) {
            val e = entries.getOrNull(vh.bindingAdapterPosition) as? Entry.TabE ?: return
            when {
                direction == ItemTouchHelper.RIGHT -> closeUndoable(e.tab)
                archived -> unarchiveTab(e.tab)
                else -> archiveTab(e.tab)
            }
            refreshOrClose()
        }
        override fun onSelectedChanged(vh: RecyclerView.ViewHolder?, actionState: Int) {
            super.onSelectedChanged(vh, actionState)
            if (actionState == ItemTouchHelper.ACTION_STATE_DRAG) {
                moved = false; maxShift = 0f; dragging = true
                vh?.itemView?.animate()?.alpha(0.85f)?.setDuration(100)?.start()
                vh?.itemView?.performHapticFeedback(android.view.HapticFeedbackConstants.LONG_PRESS)
            }
        }
        override fun onChildDraw(c: Canvas, rv: RecyclerView, vh: RecyclerView.ViewHolder, dX: Float, dY: Float, actionState: Int, isActive: Boolean) {
            if (actionState == ItemTouchHelper.ACTION_STATE_DRAG && isActive) maxShift = maxOf(maxShift, abs(dX), abs(dY))
            if (actionState == ItemTouchHelper.ACTION_STATE_SWIPE && isActive) {
                val side = if (dX > swipeAt) 1 else if (dX < -swipeAt) -1 else 0
                if (side != tinted) {
                    tinted = side
                    (vh.itemView as FrameLayout).getChildAt(0)?.foreground = when {
                        side > 0 -> SwipeTint(0xFFE5484D.toInt(), tr("Aizvērt"), dp(15).toFloat())
                        side < 0 -> SwipeTint(0xFF3B82F6.toInt(), if (archived) tr("Izņemt") else tr("Arhivēt"), dp(15).toFloat())
                        else -> null
                    }
                    if (side != 0) vh.itemView.performHapticFeedback(android.view.HapticFeedbackConstants.CLOCK_TICK)
                }
            }
            super.onChildDraw(c, rv, vh, dX, dY, actionState, isActive)
        }
        override fun clearView(rv: RecyclerView, vh: RecyclerView.ViewHolder) {
            super.clearView(rv, vh)
            vh.itemView.alpha = 1f
            tinted = 0
            (vh.itemView as FrameLayout).getChildAt(0)?.foreground = null
            // pavilkts uz sāniem par maz – tikai atgriežas vietā (izvēlne ir tikai turēšanai)
            if (!dragging) return
            dragging = false
            val target = mergeTarget
            mergeTarget = null
            val dragged = entries.getOrNull(vh.bindingAdapterPosition)
            if (target != null && dragged != null) {
                target.itemView.scaleX = 1f; target.itemView.scaleY = 1f
                val onto = entries.getOrNull(target.bindingAdapterPosition)
                if (onto != null && onto !== dragged) {
                    mergeEntries(dragged, onto)
                    saveTabs(mode); rv.post { refresh() }
                    return
                }
            }
            if (moved) { commitOrder(entries, group); saveTabs(mode) }
            else if (maxShift < dp(12)) dragged?.let { rv.post { showEntryMenu(it) } }
        }
    }
    ItemTouchHelper(touch).attachToRecyclerView(rv)

    val stack = FrameLayout(this)
    stack.addView(rv, FrameLayout.LayoutParams(-1, -1))

    // Apakšā: liela "+" (klikšķis = jauna cilne, turēt 3 s = otrs režīms) un neliela inkognito poga
    val bottom = row().apply { gravity = Gravity.CENTER; setPadding(0, dp(8), 0, dp(14)) }
    val plus = ImageView(this).apply {
        setImageResource(R.drawable.ic_add)
        imageTintList = ColorStateList.valueOf(p.bar)
        setPadding(dp(14), dp(14), dp(14), dp(14))
        background = ripple(p.accent, withAlpha(p.bar, 0x55), dp(28).toFloat())
        elevation = dp(4).toFloat()
        holdOrClick(BrowserActivity.HOLD_MS, {
            closePanel()
            val t = newTab(null, showIncognito)
            group?.let { joinGroup(t, it); saveTabs(mode) }
        }, { switchMode() })
    }
    bottom.addView(View(this), LinearLayout.LayoutParams(dp(48), 1))
    bottom.addView(plus, LinearLayout.LayoutParams(dp(56), dp(56)).apply { leftMargin = dp(24); rightMargin = dp(24) })
    val incogBtn = ImageView(this).apply {
        setImageResource(R.drawable.ic_incognito)
        imageTintList = ColorStateList.valueOf(p.text)
        setPadding(dp(11), dp(11), dp(11), dp(11))
        background = ripple(p.field, withAlpha(p.text, 0x33), dp(24).toFloat())
        contentDescription = tr("Jauna inkognito cilne")
        setOnClickListener { closePanel(); newTab(null, true) }
        visibility = if (showIncognito || group != null || mode == Mode.SECRET) View.INVISIBLE else View.VISIBLE
    }
    bottom.addView(incogBtn, LinearLayout.LayoutParams(dp(48), dp(48)))
    // apakšā labajā stūrī – grāmatzīmes
    val bottomBox = FrameLayout(this).apply {
        addView(bottom, FrameLayout.LayoutParams(-1, -2))
        addView(ImageView(context).apply {
            setImageResource(R.drawable.ic_star)
            imageTintList = ColorStateList.valueOf(p.accent)
            setPadding(dp(11), dp(11), dp(11), dp(11))
            background = ripple(p.field, withAlpha(p.text, 0x33), dp(24).toFloat())
            contentDescription = tr("Grāmatzīmes")
            setOnClickListener { openBookmarks(inNew = true, incognito = showIncognito) }
        }, FrameLayout.LayoutParams(dp(48), dp(48), Gravity.END or Gravity.TOP).apply { rightMargin = dp(10); topMargin = dp(12) })
    }
    val foot = column()
    closedTabs.lastOrNull()?.let { c ->
        val bar = row().apply {
            gravity = Gravity.CENTER_VERTICAL
            background = rounded(p.bar, dp(14).toFloat(), 1, p.divider)
            elevation = dp(4).toFloat()
            setPadding(dp(14), dp(4), dp(6), dp(4))
        }
        bar.addView(label(tr("Aizvērta: {0}", c.tab.title.ifBlank { Uri.parse(c.tab.url).host ?: tr("Jauna cilne") }), p.text, 13f), lp(0, -2, 1f))
        bar.addView(label(tr("Atsaukt") + if (closedTabs.size > 1) " (${closedTabs.size})" else "", p.accent, 14f, bold = true).apply {
            setPadding(dp(12), dp(10), dp(12), dp(10))
            background = ripple(0, withAlpha(p.accent, 0x22), dp(10).toFloat())
            setOnClickListener { undoClose(); refresh() }
        })
        foot.addView(bar, LinearLayout.LayoutParams(-1, -2).apply { setMargins(dp(12), 0, dp(12), 0) })
    }
    if (!archived) foot.addView(bottomBox) else foot.setPadding(0, 0, 0, dp(14))
    stack.addView(foot, FrameLayout.LayoutParams(-1, -2, Gravity.BOTTOM))
    body.addView(stack, lp(h = 0, weight = 1f))

    val count = entries.sumOf { if (it is Entry.GroupE) it.tabs.size else 1 }
    val title = when {
        archived -> tr("Arhīvs") + " ($count)"
        group != null -> "${group.name} ($count)"
        showIncognito -> "Inkognito ($count)"
        else -> tr("Cilnes") + " ($count)"
    }
    val action: Pair<String, () -> Unit>? = when {
        archived -> null
        group != null -> tr("Pārdēvēt") to { renameGroup(group) { refresh() } }
        count > 0 -> tr("Aizvērt visas") to {
            confirm(if (showIncognito) tr("Aizvērt visas inkognito cilnes?") else tr("Aizvērt visas cilnes?")) { closeAll(showIncognito); closePanel() }
        }
        else -> null
    }
    keepUndo = true
    val v = try { openPanel("tabs", title, action, body) } finally { keepUndo = false }
    v.setBackgroundColor(p.bg)
    val head = (v as LinearLayout).getChildAt(0) as LinearLayout
    head.setBackgroundColor(p.bar)
    (head.getChildAt(0) as ImageView).imageTintList = ColorStateList.valueOf(p.text)
    (head.getChildAt(1) as TextView).setTextColor(group?.color ?: p.text)
    // «Cilnes (n)  Arhīvs (n)» – pārslēgs augšā, ja arhīvā kaut kas ir
    val nA = archive[mode]!!.size
    if (group == null && !showIncognito && (archived || nA > 0)) {
        val title1 = head.getChildAt(1) as TextView
        fun link(text: String, onClick: () -> Unit) = label(text, p.accent, 16f, bold = true).apply {
            setPadding(dp(8), dp(10), dp(8), dp(10))
            background = ripple(0, withAlpha(p.accent, 0x22), dp(8).toFloat())
            setOnClickListener { onClick() }
        }
        title1.layoutParams = LinearLayout.LayoutParams(-2, -2)
        title1.textSize = 16f
        if (archived) head.addView(link(tr("Cilnes") + " ($nN)") { openTabs(false) }, 1)
        else head.addView(link(tr("Arhīvs") + " ($nA)") { openTabs(false, archived = true) }, 2)
        head.addView(View(this), 3, LinearLayout.LayoutParams(0, 1, 1f))
    }
    if (archived) { head.getChildAt(0).setOnClickListener { openTabs(false) }; v.tag = "tabgroup" }
    // grupas skatā "atpakaļ" atgriežas pie visām cilnēm
    if (group != null) { head.getChildAt(0).setOnClickListener { openTabs(showIncognito) }; v.tag = "tabgroup" }
}

/** Uzvelk vienu ierakstu uz otru: izveido grupu vai pievieno esošai. */
private fun BrowserActivity.mergeEntries(dragged: Any, onto: Any) {
    val gs = groups[mode]!!
    when {
        dragged is Entry.TabE && onto is Entry.TabE -> {
            val g = onto.tab.group?.let { gs[it] } ?: newGroup().also { onto.tab.group = it.id }
            joinGroup(dragged.tab, g)
        }
        dragged is Entry.TabE && onto is Entry.GroupE -> joinGroup(dragged.tab, onto.group)
        dragged is Entry.GroupE && onto is Entry.TabE -> joinGroup(onto.tab, dragged.group)
        dragged is Entry.GroupE && onto is Entry.GroupE -> dragged.tabs.forEach { joinGroup(it, onto.group) }
    }
}

/** Pārnes režģa secību uz ciļņu sarakstu. */
private fun BrowserActivity.commitOrder(entries: List<Any>, group: TabGroup?) {
    val list = tabs[mode]!!
    val ordered = entries.flatMap { e -> when (e) { is Entry.TabE -> listOf(e.tab); is Entry.GroupE -> e.tabs; else -> emptyList() } }
    if (group == null) {
        val rest = list.filter { it !in ordered }
        list.clear(); list.addAll(ordered); list.addAll(rest)
    } else {
        // grupas iekšienē: aizvieto grupas ciļņu vietas sarakstā jaunajā secībā
        val slots = list.indices.filter { list[it] in ordered }
        slots.forEachIndexed { i, idx -> list[idx] = ordered[i] }
    }
}

private fun BrowserActivity.renameGroup(g: TabGroup, then: () -> Unit) {
    val input = dialogInput(g.name).apply {
        setSelectAllOnFocus(true)
        inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_CAP_SENTENCES
    }
    val wrap = FrameLayout(this).apply { setPadding(dp(20), dp(8), dp(20), 0); addView(input) }
    AlertDialog.Builder(this, dialogTheme())
        .setTitle(tr("Grupas nosaukums"))
        .setView(wrap)
        .setPositiveButton(tr("Saglabāt")) { _, _ -> g.name = input.text.toString().trim().ifBlank { g.name }; saveTabs(mode); then() }
        .setNegativeButton(tr("Atcelt")) { _, _ -> then() }
        .show()
    input.requestFocus()
}
