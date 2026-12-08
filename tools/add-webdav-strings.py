import json
import os
import sys

HERE = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
                    "src", "mpvw-app", "Languages")

EN = {
    "RemoteLibraryProtocolLabel": "Protocol",
    "RemoteLibraryProtocolSmb": "Windows share",
    "RemoteLibraryProtocolWebDav": "WebDAV",
    "RemoteLibraryDavUrl": "WebDAV address",
    "RemoteLibraryDavUrlPlaceholder": "https://server/dav/folder/",
    "RemoteLibraryDavInvalidUrl": "Enter an http or https WebDAV folder address, such as https://server/dav/folder/. An address with a user name, password, query or fragment is not accepted.",
    "RemoteLibraryDavUser": "User name",
    "RemoteLibraryDavPassword": "Password",
    "RemoteLibraryDavPasswordStored": "A password is saved for this source. Leave it empty to keep it, or type a new one to replace it.",
    "RemoteLibraryDavAnonymous": "Connect without a password",
    "RemoteLibraryDavCredentialsNote": "The user name and password are kept in the Windows credential store under this source, never in the source file. Removing the source removes its saved password.",
    "RemoteLibraryStatusMissing": "Folder not found",
    "RemoteLibraryStatusMalformed": "Unreadable answer from the server",
    "RemoteLibraryDavOutOfRoot": "The server offered an item outside this source's folder. It was not opened.",
    "RemoteLibraryDavRelayFailed": "Could not start a local playback relay for this WebDAV source.",
    "RemoteLibraryFolderUp": "Up one folder",
}

ZH_CN = {
    "RemoteLibraryProtocolLabel": "协议",
    "RemoteLibraryProtocolSmb": "Windows 共享",
    "RemoteLibraryProtocolWebDav": "WebDAV",
    "RemoteLibraryDavUrl": "WebDAV 地址",
    "RemoteLibraryDavUrlPlaceholder": "https://server/dav/文件夹/",
    "RemoteLibraryDavInvalidUrl": "请输入 http 或 https 的 WebDAV 文件夹地址，例如 https://server/dav/folder/。地址里带用户名、口令、查询串或片段的不接受。",
    "RemoteLibraryDavUser": "用户名",
    "RemoteLibraryDavPassword": "口令",
    "RemoteLibraryDavPasswordStored": "此来源已保存口令。留空表示保留，输入新口令表示替换。",
    "RemoteLibraryDavAnonymous": "不使用口令连接",
    "RemoteLibraryDavCredentialsNote": "用户名和口令保存在 Windows 凭据管理器中，按来源绑定，不写进来源文件。删除来源会一并删除它保存的口令。",
    "RemoteLibraryStatusMissing": "文件夹不存在",
    "RemoteLibraryStatusMalformed": "服务器返回的内容无法解析",
    "RemoteLibraryDavOutOfRoot": "服务器给出了此来源文件夹之外的项目，未打开。",
    "RemoteLibraryDavRelayFailed": "无法为这个 WebDAV 来源启动本机播放中继。",
    "RemoteLibraryFolderUp": "上一级文件夹",
}

ZH_TW = {
    "RemoteLibraryProtocolLabel": "協定",
    "RemoteLibraryProtocolSmb": "Windows 共用",
    "RemoteLibraryProtocolWebDav": "WebDAV",
    "RemoteLibraryDavUrl": "WebDAV 位址",
    "RemoteLibraryDavUrlPlaceholder": "https://server/dav/資料夾/",
    "RemoteLibraryDavInvalidUrl": "請輸入 http 或 https 的 WebDAV 資料夾位址，例如 https://server/dav/folder/。位址中帶使用者名稱、密碼、查詢字串或片段的概不接受。",
    "RemoteLibraryDavUser": "使用者名稱",
    "RemoteLibraryDavPassword": "密碼",
    "RemoteLibraryDavPasswordStored": "此來源已儲存密碼。留空表示保留，輸入新密碼表示取代。",
    "RemoteLibraryDavAnonymous": "不使用密碼連線",
    "RemoteLibraryDavCredentialsNote": "使用者名稱和密碼保存在 Windows 認證管理員中，依來源綁定，不寫進來源檔案。刪除來源會一併刪除它儲存的密碼。",
    "RemoteLibraryStatusMissing": "資料夾不存在",
    "RemoteLibraryStatusMalformed": "伺服器傳回的內容無法解析",
    "RemoteLibraryDavOutOfRoot": "伺服器提供了此來源資料夾之外的項目，未開啟。",
    "RemoteLibraryDavRelayFailed": "無法為這個 WebDAV 來源啟動本機播放中繼。",
    "RemoteLibraryFolderUp": "上一層資料夾",
}

DE = {
    "RemoteLibraryProtocolLabel": "Protokoll",
    "RemoteLibraryProtocolSmb": "Windows-Freigabe",
    "RemoteLibraryProtocolWebDav": "WebDAV",
    "RemoteLibraryDavUrl": "WebDAV-Adresse",
    "RemoteLibraryDavUrlPlaceholder": "https://server/dav/ordner/",
    "RemoteLibraryDavInvalidUrl": "Geben Sie eine http- oder https-WebDAV-Ordneradresse ein, zum Beispiel https://server/dav/folder/. Eine Adresse mit Benutzername, Kennwort, Abfrage oder Fragment wird nicht angenommen.",
    "RemoteLibraryDavUser": "Benutzername",
    "RemoteLibraryDavPassword": "Kennwort",
    "RemoteLibraryDavPasswordStored": "Für diese Quelle ist ein Kennwort gespeichert. Leer lassen behält es, ein neues ersetzt es.",
    "RemoteLibraryDavAnonymous": "Ohne Kennwort verbinden",
    "RemoteLibraryDavCredentialsNote": "Benutzername und Kennwort liegen im Windows-Anmeldeinformationsspeicher unter dieser Quelle, nie in der Quelldatei. Das Entfernen der Quelle entfernt ihr gespeichertes Kennwort.",
    "RemoteLibraryStatusMissing": "Ordner nicht gefunden",
    "RemoteLibraryStatusMalformed": "Unlesbare Antwort des Servers",
    "RemoteLibraryDavOutOfRoot": "Der Server bot ein Element außerhalb des Ordners dieser Quelle an. Es wurde nicht geöffnet.",
    "RemoteLibraryDavRelayFailed": "Für diese WebDAV-Quelle konnte kein lokaler Wiedergabe-Relay gestartet werden.",
    "RemoteLibraryFolderUp": "Eine Ebene höher",
}

ES = {
    "RemoteLibraryProtocolLabel": "Protocolo",
    "RemoteLibraryProtocolSmb": "Recurso compartido de Windows",
    "RemoteLibraryProtocolWebDav": "WebDAV",
    "RemoteLibraryDavUrl": "Dirección WebDAV",
    "RemoteLibraryDavUrlPlaceholder": "https://servidor/dav/carpeta/",
    "RemoteLibraryDavInvalidUrl": "Escriba una dirección de carpeta WebDAV http o https, por ejemplo https://servidor/dav/carpeta/. No se acepta una dirección con usuario, contraseña, consulta o fragmento.",
    "RemoteLibraryDavUser": "Nombre de usuario",
    "RemoteLibraryDavPassword": "Contraseña",
    "RemoteLibraryDavPasswordStored": "Hay una contraseña guardada para este origen. Déjelo vacío para conservarla o escriba una nueva para reemplazarla.",
    "RemoteLibraryDavAnonymous": "Conectar sin contraseña",
    "RemoteLibraryDavCredentialsNote": "El nombre de usuario y la contraseña se guardan en el almacén de credenciales de Windows bajo este origen, nunca en el archivo de orígenes. Quitar el origen elimina su contraseña guardada.",
    "RemoteLibraryStatusMissing": "Carpeta no encontrada",
    "RemoteLibraryStatusMalformed": "Respuesta ilegible del servidor",
    "RemoteLibraryDavOutOfRoot": "El servidor ofreció un elemento fuera de la carpeta de este origen. No se abrió.",
    "RemoteLibraryDavRelayFailed": "No se pudo iniciar un relé de reproducción local para este origen WebDAV.",
    "RemoteLibraryFolderUp": "Subir una carpeta",
}

FR = {
    "RemoteLibraryProtocolLabel": "Protocole",
    "RemoteLibraryProtocolSmb": "Partage Windows",
    "RemoteLibraryProtocolWebDav": "WebDAV",
    "RemoteLibraryDavUrl": "Adresse WebDAV",
    "RemoteLibraryDavUrlPlaceholder": "https://serveur/dav/dossier/",
    "RemoteLibraryDavInvalidUrl": "Saisissez une adresse de dossier WebDAV http ou https, par exemple https://serveur/dav/dossier/. Une adresse contenant un nom d'utilisateur, un mot de passe, une requête ou un fragment est refusée.",
    "RemoteLibraryDavUser": "Nom d'utilisateur",
    "RemoteLibraryDavPassword": "Mot de passe",
    "RemoteLibraryDavPasswordStored": "Un mot de passe est enregistré pour cette source. Laissez vide pour le conserver, ou saisissez-en un nouveau pour le remplacer.",
    "RemoteLibraryDavAnonymous": "Se connecter sans mot de passe",
    "RemoteLibraryDavCredentialsNote": "Le nom d'utilisateur et le mot de passe sont conservés dans le gestionnaire d'identifiants Windows sous cette source, jamais dans le fichier des sources. Supprimer la source supprime son mot de passe enregistré.",
    "RemoteLibraryStatusMissing": "Dossier introuvable",
    "RemoteLibraryStatusMalformed": "Réponse illisible du serveur",
    "RemoteLibraryDavOutOfRoot": "Le serveur a proposé un élément hors du dossier de cette source. Il n'a pas été ouvert.",
    "RemoteLibraryDavRelayFailed": "Impossible de démarrer un relais de lecture local pour cette source WebDAV.",
    "RemoteLibraryFolderUp": "Dossier parent",
}

JA = {
    "RemoteLibraryProtocolLabel": "プロトコル",
    "RemoteLibraryProtocolSmb": "Windows 共有",
    "RemoteLibraryProtocolWebDav": "WebDAV",
    "RemoteLibraryDavUrl": "WebDAV アドレス",
    "RemoteLibraryDavUrlPlaceholder": "https://server/dav/folder/",
    "RemoteLibraryDavInvalidUrl": "http または https の WebDAV フォルダーのアドレスを入力してください（例: https://server/dav/folder/）。ユーザー名・パスワード・クエリ・フラグメントを含むアドレスは受け付けません。",
    "RemoteLibraryDavUser": "ユーザー名",
    "RemoteLibraryDavPassword": "パスワード",
    "RemoteLibraryDavPasswordStored": "このソースにはパスワードが保存されています。空のままなら維持し、入力すると置き換えます。",
    "RemoteLibraryDavAnonymous": "パスワードなしで接続",
    "RemoteLibraryDavCredentialsNote": "ユーザー名とパスワードはこのソースの Windows 資格情報として保存され、ソースファイルには書き込まれません。ソースを削除すると保存されたパスワードも削除されます。",
    "RemoteLibraryStatusMissing": "フォルダーが見つかりません",
    "RemoteLibraryStatusMalformed": "サーバーの応答を解釈できません",
    "RemoteLibraryDavOutOfRoot": "このソースのフォルダー外の項目が返されたため、開きませんでした。",
    "RemoteLibraryDavRelayFailed": "この WebDAV ソース用のローカル再生リレーを開始できませんでした。",
    "RemoteLibraryFolderUp": "1 つ上のフォルダー",
}

KO = {
    "RemoteLibraryProtocolLabel": "프로토콜",
    "RemoteLibraryProtocolSmb": "Windows 공유",
    "RemoteLibraryProtocolWebDav": "WebDAV",
    "RemoteLibraryDavUrl": "WebDAV 주소",
    "RemoteLibraryDavUrlPlaceholder": "https://server/dav/folder/",
    "RemoteLibraryDavInvalidUrl": "http 또는 https WebDAV 폴더 주소를 입력하세요(예: https://server/dav/folder/). 사용자 이름, 암호, 쿼리 또는 조각이 포함된 주소는 허용되지 않습니다.",
    "RemoteLibraryDavUser": "사용자 이름",
    "RemoteLibraryDavPassword": "암호",
    "RemoteLibraryDavPasswordStored": "이 원본에 암호가 저장되어 있습니다. 비워 두면 유지되고, 새로 입력하면 교체됩니다.",
    "RemoteLibraryDavAnonymous": "암호 없이 연결",
    "RemoteLibraryDavCredentialsNote": "사용자 이름과 암호는 이 원본의 Windows 자격 증명에 저장되며 원본 파일에는 기록되지 않습니다. 원본을 제거하면 저장된 암호도 제거됩니다.",
    "RemoteLibraryStatusMissing": "폴더를 찾을 수 없음",
    "RemoteLibraryStatusMalformed": "서버 응답을 읽을 수 없음",
    "RemoteLibraryDavOutOfRoot": "서버가 이 원본의 폴더 밖 항목을 제공했습니다. 열지 않았습니다.",
    "RemoteLibraryDavRelayFailed": "이 WebDAV 원본에 대한 로컬 재생 릴레이를 시작할 수 없습니다.",
    "RemoteLibraryFolderUp": "한 폴더 위로",
}

RU = {
    "RemoteLibraryProtocolLabel": "Протокол",
    "RemoteLibraryProtocolSmb": "Общий ресурс Windows",
    "RemoteLibraryProtocolWebDav": "WebDAV",
    "RemoteLibraryDavUrl": "Адрес WebDAV",
    "RemoteLibraryDavUrlPlaceholder": "https://server/dav/folder/",
    "RemoteLibraryDavInvalidUrl": "Введите адрес папки WebDAV по http или https, например https://server/dav/folder/. Адрес с именем пользователя, паролем, запросом или фрагментом не принимается.",
    "RemoteLibraryDavUser": "Имя пользователя",
    "RemoteLibraryDavPassword": "Пароль",
    "RemoteLibraryDavPasswordStored": "Для этого источника сохранён пароль. Оставьте пустым, чтобы сохранить его, или введите новый, чтобы заменить.",
    "RemoteLibraryDavAnonymous": "Подключаться без пароля",
    "RemoteLibraryDavCredentialsNote": "Имя пользователя и пароль хранятся в диспетчере учётных данных Windows под этим источником и никогда не попадают в файл источников. Удаление источника удаляет сохранённый пароль.",
    "RemoteLibraryStatusMissing": "Папка не найдена",
    "RemoteLibraryStatusMalformed": "Нечитаемый ответ сервера",
    "RemoteLibraryDavOutOfRoot": "Сервер предложил элемент вне папки этого источника. Он не был открыт.",
    "RemoteLibraryDavRelayFailed": "Не удалось запустить локальный посредник воспроизведения для этого источника WebDAV.",
    "RemoteLibraryFolderUp": "На уровень выше",
}

FILES = {
    "en-US.json": EN,
    "zh-CN.json": ZH_CN,
    "zh-TW.json": ZH_TW,
    "de-DE.json": DE,
    "es-ES.json": ES,
    "fr-FR.json": FR,
    "ja-JP.json": JA,
    "ko-KR.json": KO,
    "ru-RU.json": RU,
}


def add_keys(path, additions):
    """Append keys to a UTF-8-BOM, CRLF language file without touching a byte before them."""
    raw = open(path, "rb").read()
    bom = raw.startswith(b"\xef\xbb\xbf")
    existing = json.loads(raw.decode("utf-8-sig"))

    new_keys = [key for key in additions if key not in existing]
    if not new_keys:
        return 0, existing

    if not raw.endswith(b"}\r\n"):
        raise SystemExit("%s: does not end with '}' + CRLF - refusing to edit" % path)

    body = raw[:-4].rstrip(b"\r\n")
    if not body.endswith(b'"'):
        raise SystemExit("%s: last entry does not end with a quote" % path)

    lines = [b"  " + json.dumps(key, ensure_ascii=False).encode("utf-8") + b": "
             + json.dumps(additions[key], ensure_ascii=False).encode("utf-8")
             for key in new_keys]

    payload = body + b",\r\n" + b",\r\n".join(lines) + b"\r\n}\r\n"

    open(path, "wb").write(payload)

    reparsed = json.loads(payload.decode("utf-8-sig"))
    for key in new_keys:
        if key not in reparsed:
            raise SystemExit("%s: %s did not land" % (path, key))
    if len(reparsed) != len(existing) + len(new_keys):
        raise SystemExit("%s: key count moved unexpectedly" % path)
    if payload.startswith(b"\xef\xbb\xbf") != bom:
        raise SystemExit("%s: BOM changed" % path)
    if list(reparsed) != list(existing) + new_keys:
        raise SystemExit("%s: key order moved" % path)

    return len(new_keys), reparsed


def main():
    for name, additions in FILES.items():
        path = os.path.join(HERE, name)
        if not os.path.exists(path):
            raise SystemExit("missing %s" % path)
        added, parsed = add_keys(path, additions)
        print("%-12s +%d keys, %d total" % (name, added, len(parsed)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
