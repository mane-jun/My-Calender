package com.mycalender.widget

import android.content.Context
import org.json.JSONException
import org.json.JSONObject

internal class WidgetAppearanceStore(context: Context) {
    private val prefs = context.getSharedPreferences("widget_appearance", Context.MODE_PRIVATE)

    fun load(widgetId: Int): WidgetAppearance {
        val defaults = WidgetAppearance()
        val stored = prefs.getString(widgetId.toString(), null) ?: return defaults
        return try {
            val values = JSONObject(stored)
            WidgetAppearance(
                theme = WidgetTheme.fromName(values.optString("theme")),
                transparency = values.optInt("transparency", defaults.transparency),
                dateSize = values.optInt("date_size", defaults.dateSize),
                titleSize = values.optInt("title_size", defaults.titleSize),
            ).bounded()
        } catch (_: JSONException) {
            defaults
        }
    }

    fun save(widgetId: Int, appearance: WidgetAppearance) {
        val value = appearance.bounded()
        val stored = JSONObject()
            .put("theme", value.theme.name)
            .put("transparency", value.transparency)
            .put("date_size", value.dateSize)
            .put("title_size", value.titleSize)
        prefs.edit().putString(widgetId.toString(), stored.toString()).apply()
    }

    fun remove(widgetIds: IntArray) {
        prefs.edit().apply {
            widgetIds.forEach { remove(it.toString()) }
        }.apply()
    }
}
