mod dotnet;

use tauri::Manager;
use tauri_plugin_dialog::DialogExt;

#[tauri::command]
fn launch_arguments() -> Result<Vec<String>, String> {
    std::env::args_os()
        .skip(1)
        .filter(|arg| !arg.to_string_lossy().starts_with("-psn_"))
        .map(|arg| {
            arg.into_string()
                .map_err(|_| "Invalid UTF-8 launch argument".to_owned())
        })
        .collect()
}

#[tauri::command]
async fn choose_workspace(app: tauri::AppHandle) -> Result<Option<String>, String> {
    tauri::async_runtime::spawn_blocking(move || {
        app.dialog()
            .file()
            .blocking_pick_folder()
            .map(|folder| {
                folder
                    .into_path()
                    .map(|path| path.to_string_lossy().into_owned())
                    .map_err(|error| error.to_string())
            })
            .transpose()
    })
    .await
    .map_err(|error| error.to_string())?
}

#[tauri::command]
async fn bridge_send(
    runtime: tauri::State<'_, dotnet::RuntimeHost>,
    frame: serde_json::Value,
) -> Result<(), String> {
    runtime.dispatch(&frame)
}

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    let runtime_root =
        dotnet::locate_runtime_root().expect("failed to locate bundled .NET runtime directory");
    let runtime_config = runtime_root.join("RuntimeHost.runtimeconfig.json");
    let runtime_host = dotnet::RuntimeHost::start(
        &runtime_root,
        &runtime_config,
        &launch_arguments().expect("invalid arguments"),
    )
    .expect("failed to start bundled .NET runtime");

    let app = tauri::Builder::default()
        .manage(runtime_host)
        .plugin(tauri_plugin_opener::init())
        .plugin(tauri_plugin_dialog::init())
        .invoke_handler(tauri::generate_handler![
            bridge_send,
            choose_workspace,
            launch_arguments
        ])
        .setup(|app| {
            app.state::<dotnet::RuntimeHost>()
                .set_app_handle(app.handle().clone())
                .map_err(std::io::Error::other)?;
            Ok(())
        })
        .build(tauri::generate_context!())
        .expect("failed to build Tauri application");

    app.run(|_, _| {});
}
