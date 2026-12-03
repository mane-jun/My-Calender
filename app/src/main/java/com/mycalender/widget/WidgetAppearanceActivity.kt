package com.mycalender.widget

import android.appwidget.AppWidgetManager
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.graphics.drawable.GradientDrawable
import android.os.Bundle
import android.view.View
import android.view.ViewGroup.LayoutParams.MATCH_PARENT
import android.view.ViewGroup.LayoutParams.WRAP_CONTENT
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.RadioButton
import android.widget.RadioGroup
import android.widget.RemoteViews
import android.widget.SeekBar
import com.mycalender.R
import com.mycalender.tasks.DueDate
import com.mycalender.tasks.seoulZone
import com.mycalender.ui.ScreenActivity
import java.time.LocalDate
import java.time.LocalTime

class WidgetAppearanceActivity : ScreenActivity() {
    private val store by lazy { WidgetAppearanceStore(this) }
    private var widgetId = AppWidgetManager.INVALID_APPWIDGET_ID
    private var appearance = WidgetAppearance()

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        widgetId = intent.getIntExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, AppWidgetManager.INVALID_APPWIDGET_ID)
        if (!isOurWidget()) {
            finish()
            return
        }

        appearance = store.load(widgetId)
        savedInstanceState?.let { state ->
            appearance = WidgetAppearance(
                theme = WidgetTheme.fromName(state.getString("theme")),
                transparency = state.getInt("transparency", appearance.transparency),
                dateSize = state.getInt("date_size", appearance.dateSize),
                titleSize = state.getInt("title_size", appearance.titleSize),
            ).bounded()
        }
        showSettings()
    }

    override fun onSaveInstanceState(outState: Bundle) {
        super.onSaveInstanceState(outState)
        outState.putString("theme", appearance.theme.name)
        outState.putInt("transparency", appearance.transparency)
        outState.putInt("date_size", appearance.dateSize)
        outState.putInt("title_size", appearance.titleSize)
    }

    private fun showSettings() {
        val root = page()
        root.add(text("위젯 화면 설정", 27f, bold = true))
        root.add(text("미리보기", bold = true), 18)

        val preview = FrameLayout(this).apply {
            background = GradientDrawable(GradientDrawable.Orientation.TL_BR, intArrayOf(
                getColor(R.color.card), getColor(R.color.widget_light_card),
            )).apply { cornerRadius = dp(24).toFloat() }
        }
        val sampleDate = dueLabel(DueDate(LocalDate.now(seoulZone), LocalTime.of(18, 0)))
        val sample = previewViews(sampleDate).apply(this, preview)
        preview.addView(sample, FrameLayout.LayoutParams(MATCH_PARENT, WRAP_CONTENT))
        root.add(preview, 6)

        fun updatePreview() = previewViews(sampleDate).reapply(this, sample)

        root.add(text("테마", bold = true), 20)
        val light = themeChoice("라이트")
        val dark = themeChoice("다크")
        val themes = RadioGroup(this).apply {
            orientation = LinearLayout.HORIZONTAL
            addView(light, RadioGroup.LayoutParams(0, WRAP_CONTENT, 1f))
            addView(dark, RadioGroup.LayoutParams(0, WRAP_CONTENT, 1f))
            check(if (appearance.theme == WidgetTheme.LIGHT) light.id else dark.id)
            setOnCheckedChangeListener { _, checkedId ->
                appearance = appearance.copy(theme = if (checkedId == light.id) WidgetTheme.LIGHT else WidgetTheme.DARK)
                updatePreview()
            }
        }
        root.add(themes)

        val transparency = root.slider("배경 투명도", WidgetAppearance.transparencyRange, appearance.transparency, "%") {
            appearance = appearance.copy(transparency = it)
            updatePreview()
        }
        val date = root.slider("날짜 글자 크기", WidgetAppearance.dateSizeRange, appearance.dateSize, "sp") {
            appearance = appearance.copy(dateSize = it)
            updatePreview()
        }
        val title = root.slider("일정 글자 크기", WidgetAppearance.titleSizeRange, appearance.titleSize, "sp") {
            appearance = appearance.copy(titleSize = it)
            updatePreview()
        }

        root.add(button("기본값으로") {
            val defaults = WidgetAppearance()
            themes.check(dark.id)
            transparency.progress = defaults.transparency
            date.progress = defaults.dateSize
            title.progress = defaults.titleSize
        }, 14)
        root.add(row().apply {
            cell(button("취소") { finish() })
            cell(button("저장", primary = true) { save() }, gap = 8)
        }, 10)
    }

    private fun previewViews(sampleDate: String) = RemoteViews(packageName, R.layout.widget_appearance_preview).apply {
        val style = WidgetStyle(this@WidgetAppearanceActivity, appearance)
        style.applySurface(this)
        style.applyHeading(this, dateHeading = true)
        style.applyRow(this, completed = false)
        setTextViewText(R.id.section_label, "오늘")
        setTextViewText(R.id.row_title, "과제 제출")
        setTextViewText(R.id.row_due, sampleDate)
        setViewVisibility(R.id.row_star, View.GONE)
    }

    private fun themeChoice(label: String) = RadioButton(this).apply {
        id = View.generateViewId()
        text = label
        setTextColor(getColor(R.color.foreground))
        minimumHeight = dp(48)
    }

    private fun LinearLayout.slider(
        label: String,
        range: IntRange,
        value: Int,
        unit: String,
        changed: (Int) -> Unit,
    ): SeekBar {
        val readout = text("$label  $value$unit", bold = true)
        add(readout, 12)
        val slider = SeekBar(this@WidgetAppearanceActivity).apply {
            contentDescription = label
            min = range.first
            max = range.last
            progress = value
            minimumHeight = dp(48)
            setOnSeekBarChangeListener(object : SeekBar.OnSeekBarChangeListener {
                override fun onProgressChanged(seekBar: SeekBar, progress: Int, fromUser: Boolean) {
                    readout.text = "$label  $progress$unit"
                    changed(progress)
                }

                override fun onStartTrackingTouch(seekBar: SeekBar) = Unit
                override fun onStopTrackingTouch(seekBar: SeekBar) = Unit
            })
        }
        add(slider)
        return slider
    }

    private fun isOurWidget(): Boolean = AppWidgetManager.getInstance(this).getAppWidgetInfo(widgetId)?.provider ==
        ComponentName(this, ScheduleWidget::class.java)

    private fun save() {
        if (isOurWidget()) {
            store.save(widgetId, appearance)
            ScheduleWidget.render(this, intArrayOf(widgetId))
        }
        finish()
    }

    companion object {
        fun intent(context: Context, widgetId: Int): Intent = Intent(context, WidgetAppearanceActivity::class.java)
            .putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, widgetId)
    }
}
