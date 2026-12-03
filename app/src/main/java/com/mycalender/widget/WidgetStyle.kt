package com.mycalender.widget

import android.content.Context
import android.util.TypedValue
import android.widget.RemoteViews
import com.mycalender.R

internal class WidgetStyle(private val context: Context, private val appearance: WidgetAppearance) {
    private val light = appearance.theme == WidgetTheme.LIGHT
    private val surface = color(R.color.background, R.color.widget_light_surface)
    private val foreground = color(R.color.foreground, R.color.widget_light_foreground)
    private val muted = color(R.color.muted, R.color.widget_light_muted)
    private val accent = color(R.color.accent, R.color.widget_light_accent)
    private val completedColor = color(R.color.completed_reminder, R.color.widget_light_completed)
    private val star = color(R.color.star, R.color.widget_light_star)
    private val addBackground = if (light) R.drawable.widget_light_button else R.drawable.widget_button
    private val checkedBackground = if (light) R.drawable.widget_light_completed_check else R.drawable.widget_completed_check

    fun applySurface(views: RemoteViews) = with(views) {
        setInt(R.id.widget_background, "setColorFilter", surface)
        setInt(R.id.widget_background, "setImageAlpha", appearance.backgroundAlpha)
    }

    fun applyHeader(views: RemoteViews) = with(views) {
        setTextColor(R.id.widget_title, foreground)
        setTextColor(R.id.widget_status, muted)
        setTextColor(R.id.widget_empty, muted)
        setTextColor(R.id.widget_refresh, accent)
        setTextColor(R.id.widget_add, accent)
        setTextColor(R.id.widget_appearance, accent)
        setInt(R.id.widget_add, "setBackgroundResource", addBackground)
    }

    fun applyHeading(views: RemoteViews, dateHeading: Boolean) = with(views) {
        setTextColor(R.id.section_label, accent)
        val size = if (dateHeading) appearance.dateHeadingSize.toFloat() else 14f
        setTextViewTextSize(R.id.section_label, TypedValue.COMPLEX_UNIT_SP, size)
    }

    fun applyRow(views: RemoteViews, completed: Boolean) = with(views) {
        setTextColor(R.id.row_title, if (completed) completedColor else foreground)
        setTextColor(R.id.row_due, if (completed) completedColor else muted)
        setTextColor(R.id.row_star, if (completed) completedColor else star)
        setTextColor(R.id.row_check, if (completed) surface else accent)
        setTextViewTextSize(R.id.row_title, TypedValue.COMPLEX_UNIT_SP, appearance.titleSize.toFloat())
        setTextViewTextSize(R.id.row_due, TypedValue.COMPLEX_UNIT_SP, appearance.dateSize.toFloat())
        setTextViewTextSize(R.id.row_star, TypedValue.COMPLEX_UNIT_SP, appearance.titleSize.toFloat())
        setTextViewText(R.id.row_check, if (completed) "✓" else "○")
        setTextViewTextSize(R.id.row_check, TypedValue.COMPLEX_UNIT_SP, if (completed) 16f else 25f)
        setInt(R.id.row_check, "setBackgroundResource", if (completed) checkedBackground else 0)
    }

    private fun color(dark: Int, lightColor: Int): Int = context.getColor(if (light) lightColor else dark)
}
