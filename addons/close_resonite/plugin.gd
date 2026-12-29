@tool
extends EditorPlugin
## Asks the running game to close like the X of its window does. Resonite only saves settings and worlds when it closes normally,
## and the editor's stop button (F8) kills it

class Connection extends EditorDebuggerPlugin:
	signal changed

	func _setup_session(id: int) -> void:
		var session := get_session(id)
		session.started.connect(changed.emit, CONNECT_DEFERRED)
		session.stopped.connect(changed.emit, CONNECT_DEFERRED)

	func is_running() -> bool:
		return get_sessions().any(func(i): return i.is_active())

	func close() -> void:
		for session in get_sessions():
			if session.is_active(): session.send_message("renderite:close", [])

var connection := Connection.new()
var button := Button.new()

func _enter_tree() -> void:
	button.text = "Close Resonite"
	button.tooltip_text = "Saves settings and worlds, then closes the game. The stop button and F8 don't save."
	button.flat = true
	button.pressed.connect(close)
	connection.changed.connect(update)
	add_debugger_plugin(connection)
	add_control_to_container(CONTAINER_TOOLBAR, button)
	update()

func _exit_tree() -> void:
	remove_debugger_plugin(connection)
	remove_control_from_container(CONTAINER_TOOLBAR, button)
	button.queue_free()

func close() -> void:
	#asked a second time, resonite closes without waiting for unfinished saves
	button.disabled = true
	button.text = "Closing..."
	connection.close()

func update() -> void:
	button.disabled = not connection.is_running()
	button.text = "Close Resonite"
