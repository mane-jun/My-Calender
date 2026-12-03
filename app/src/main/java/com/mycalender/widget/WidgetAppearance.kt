package com.mycalender.widget

import kotlin.math.roundToInt

internal enum class WidgetTheme { LIGHT, DARK;
    companion object {
        fun fromName(name: String?): WidgetTheme = entries.firstOrNull { it.name == name } ?: DARK
    }
}

internal data class WidgetAppearance(
    val theme: WidgetTheme = WidgetTheme.DARK,
    val transparency: Int = 0,
    val dateSize: Int = 12,
    val titleSize: Int = 15,
) {
    val backgroundAlpha: Int get() = (255 * (100 - transparency) / 100f).roundToInt()
    val dateHeadingSize: Int get() = dateSize + 2

    fun bounded() = copy(
        transparency = transparency.coerceIn(transparencyRange),
        dateSize = dateSize.coerceIn(dateSizeRange),
        titleSize = titleSize.coerceIn(titleSizeRange),
    )

    companion object {
        val transparencyRange = 0..80
        val dateSizeRange = 10..24
        val titleSizeRange = 11..26
    }
}
