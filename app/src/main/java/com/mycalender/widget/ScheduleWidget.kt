package com.mycalender.widget

import android.app.Activity
import android.app.PendingIntent
import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProvider
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.text.SpannableString
import android.text.Spanned
import android.text.style.StrikethroughSpan
import android.view.View
import android.widget.RemoteViews
import android.widget.RemoteViewsService
import android.widget.Toast
import com.mycalender.MyCalenderApp
import com.mycalender.R
import com.mycalender.editor.TaskEditorActivity
import com.mycalender.settings.ConnectionActivity
import com.mycalender.sync.RefreshJobService
import com.mycalender.tasks.DueDate
import com.mycalender.tasks.Snapshot
import com.mycalender.tasks.Task
import com.mycalender.tasks.TaskGroup
import com.mycalender.tasks.groupTasks
import com.mycalender.tasks.seoulZone
import java.time.LocalDate
import java.time.format.DateTimeFormatter

class ScheduleWidget : AppWidgetProvider() {
    override fun onUpdate(context: Context, manager: AppWidgetManager, ids: IntArray) {
        render(context, ids)
        if ((context.applicationContext as MyCalenderApp).connection.sourceId() != null) {
            RefreshJobService.ensurePeriodic(context)
            RefreshJobService.refresh(context)
        }
    }

    override fun onDeleted(context: Context, appWidgetIds: IntArray) {
        WidgetAppearanceStore(context).remove(appWidgetIds)
    }

    companion object {
        @Synchronized
        fun render(context: Context, widgets: IntArray? = null) {
            val manager = AppWidgetManager.getInstance(context)
            val ids = widgets ?: manager.getAppWidgetIds(ComponentName(context, ScheduleWidget::class.java))
            if (ids.isEmpty()) return

            val app = context.applicationContext as MyCalenderApp
            val source = app.connection.sourceId()
            val snapshot = app.snapshot()
            val appearances = WidgetAppearanceStore(app)
            ids.forEach { id ->
                val view = RemoteViews(context.packageName, R.layout.schedule_widget)
                val style = WidgetStyle(app, appearances.load(id))
                style.applySurface(view)
                style.applyHeader(view)
                val configured = source != null
                view.setTextViewText(R.id.widget_status, if (configured) summary(snapshot) else "노션을 연결해 주세요.")
                view.setTextViewText(R.id.widget_empty, if (configured) "표시할 일정이 없어요." else "설정을 열어 연결할 수 있어요.")
                view.setViewVisibility(R.id.widget_add, if (configured) View.VISIBLE else View.GONE)
                view.setViewVisibility(R.id.widget_refresh, if (configured) View.VISIBLE else View.GONE)
                view.setOnClickPendingIntent(R.id.widget_title, activity(context, 1, Intent(context, ConnectionActivity::class.java)))
                view.setOnClickPendingIntent(R.id.widget_status, activity(context, 1, Intent(context, ConnectionActivity::class.java)))
                view.setOnClickPendingIntent(R.id.widget_add, activity(context, 2, TaskEditorActivity.intent(context, source)))
                view.setOnClickPendingIntent(R.id.widget_refresh, activity(context, 3, WidgetActionActivity.intent(context, "refresh")))
                view.setOnClickPendingIntent(R.id.widget_appearance, activity(context, id, WidgetAppearanceActivity.intent(context, id)))

                val adapter = Intent(context, ScheduleWidgetRows::class.java)
                    .setData(Uri.parse("my-calender://widget/$id"))
                view.setRemoteAdapter(R.id.widget_list, adapter)
                view.setEmptyView(R.id.widget_list, R.id.widget_empty)

                val mutable = if (Build.VERSION.SDK_INT >= 31) PendingIntent.FLAG_MUTABLE else 0
                val rowIntent = Intent(context, WidgetActionActivity::class.java)
                    .setData(Uri.parse("my-calender://row/$id"))
                val template = PendingIntent.getActivity(context, id, rowIntent, PendingIntent.FLAG_UPDATE_CURRENT or mutable)
                view.setPendingIntentTemplate(R.id.widget_list, template)
                manager.updateAppWidget(id, view)
                manager.notifyAppWidgetViewDataChanged(id, R.id.widget_list)
            }
        }

        private fun activity(context: Context, request: Int, intent: Intent): PendingIntent =
            PendingIntent.getActivity(context, request, intent, PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE)

        fun summary(snapshot: Snapshot): String {
            val stamp = snapshot.updatedAt?.atZone(seoulZone)?.format(DateTimeFormatter.ofPattern("M/d HH:mm"))
            return when {
                snapshot.error != null && stamp != null -> "$stamp 기준 · ${snapshot.error}"
                snapshot.error != null -> snapshot.error
                stamp != null -> "마지막 갱신 $stamp"
                else -> "노션을 새로고침해 주세요."
            }
        }
    }
}

class ScheduleWidgetRows : RemoteViewsService() {
    override fun onGetViewFactory(intent: Intent): RemoteViewsFactory {
        val widgetId = intent.data?.lastPathSegment?.toIntOrNull() ?: AppWidgetManager.INVALID_APPWIDGET_ID
        return Rows(application as MyCalenderApp, widgetId)
    }

    private class Rows(private val app: MyCalenderApp, private val widgetId: Int) : RemoteViewsFactory {
        private sealed interface Row {
            data class Heading(val group: TaskGroup) : Row
            data class Item(val task: Task, val source: String) : Row
        }

        private data class Content(val rows: List<Row>, val style: WidgetStyle)

        private val appearances = WidgetAppearanceStore(app)
        @Volatile private var content = Content(emptyList(), WidgetStyle(app, appearances.load(widgetId)))
        override fun onCreate() = Unit

        override fun onDataSetChanged() {
            val source = app.connection.sourceId()
            val rows = if (source == null) emptyList() else buildList {
                val tasks = app.cache(source).snapshot().tasks
                for ((section, items) in groupTasks(tasks, LocalDate.now(seoulZone), includeCompleted = true)) {
                    add(Row.Heading(section))
                    for (task in items) add(Row.Item(task, source))
                }
            }
            content = Content(rows, WidgetStyle(app, appearances.load(widgetId)))
        }

        override fun onDestroy() { content = content.copy(rows = emptyList()) }
        override fun getCount() = content.rows.size
        override fun getLoadingView(): RemoteViews? = null
        override fun getViewTypeCount() = 2
        override fun getItemId(position: Int) = position.toLong()
        override fun hasStableIds() = false

        override fun getViewAt(position: Int): RemoteViews? {
            val (rows, style) = content
            return when (val row = rows.getOrNull(position)) {
                null -> null
                is Row.Heading -> RemoteViews(app.packageName, R.layout.schedule_heading).apply {
                    setTextViewText(R.id.section_label, row.group.label)
                    style.applyHeading(this, dateHeading = row.group != TaskGroup.COMPLETED)
                }
                is Row.Item -> RemoteViews(app.packageName, R.layout.schedule_row).apply {
                    val task = row.task
                    val completed = task.completed
                    val title = task.title.ifBlank { "제목 없는 일정" }
                    val due = dueLabel(task.due, task.dueEnd)
                    style.applyRow(this, completed)
                    setTextViewText(R.id.row_title, if (completed) crossedOut(title) else title)
                    setTextViewText(R.id.row_due, if (completed) crossedOut(due) else due)
                    setViewVisibility(R.id.row_star, if (task.important) View.VISIBLE else View.GONE)
                    val checkLabel = if (completed) "완료 취소" else "완료"
                    setContentDescription(R.id.row_check, "$title $checkLabel")
                    val checkAction = if (completed) "restore" else "complete"
                    setOnClickFillInIntent(R.id.row_check, WidgetActionActivity.fill(checkAction, row.source, task.id))
                    setOnClickFillInIntent(R.id.row_body, WidgetActionActivity.fill("edit", row.source, task.id))
                }
            }
        }

        private fun crossedOut(value: String): CharSequence = SpannableString(value).apply {
            setSpan(StrikethroughSpan(), 0, length, Spanned.SPAN_EXCLUSIVE_EXCLUSIVE)
        }
    }
}

fun dueLabel(due: DueDate?, rangeEnd: DueDate? = null): String {
    if (due == null) return "날짜 미정"
    val day = due.date.format(DateTimeFormatter.ofPattern("M/d"))
    val time = due.time?.format(DateTimeFormatter.ofPattern("HH:mm"))
    val start = if (time == null) "$day · 종일" else "$day · $time"
    return if (rangeEnd == null) start else "$start ~ ${dueLabel(rangeEnd)}"
}

class WidgetActionActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val app = application as MyCalenderApp
        val source = intent.getStringExtra(SOURCE)
        val task = intent.getStringExtra(TASK)
        when (val action = intent.getStringExtra(ACTION)) {
            "refresh" -> {
                if (!RefreshJobService.refresh(this)) toast("새로고침을 예약하지 못했어요.")
            }
            "complete", "restore" -> if (source != null && task != null && source == app.connection.sourceId()) {
                val completed = action == "complete"
                if (!RefreshJobService.setCompleted(this, source, task, completed)) {
                    toast(if (completed) "완료를 예약하지 못했어요." else "완료 취소를 예약하지 못했어요.")
                }
            }
            "edit" -> if (source != null && task != null && source == app.connection.sourceId()) {
                startActivity(TaskEditorActivity.intent(this, source, taskId = task))
            }
        }
        finish()
    }

    private fun toast(message: String) = Toast.makeText(this, message, Toast.LENGTH_SHORT).show()

    companion object {
        private const val ACTION = "action"
        private const val SOURCE = "source"
        private const val TASK = "task"

        fun intent(context: Context, action: String): Intent =
            Intent(context, WidgetActionActivity::class.java).putExtra(ACTION, action)

        fun fill(action: String, source: String, task: String): Intent =
            Intent().putExtra(ACTION, action).putExtra(SOURCE, source).putExtra(TASK, task)
    }
}
