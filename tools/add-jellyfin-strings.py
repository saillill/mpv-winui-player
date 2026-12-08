import json
import os
import sys

HERE = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
                    "src", "mpvw-app", "Languages")

EN = {
    "RemoteLibraryProtocolJellyfin": "Jellyfin",
    "RemoteLibraryJellyfinUrl": "Server address",
    "RemoteLibraryJellyfinUrlPlaceholder": "http://192.168.1.10:8096",
    "RemoteLibraryJellyfinInvalidUrl": "Enter an http or https Jellyfin server address, such as http://192.168.1.10:8096. An address with a user name, password, query or fragment is not accepted.",
    "RemoteLibraryJellyfinUser": "User name",
    "RemoteLibraryJellyfinPassword": "Password",
    "RemoteLibraryJellyfinCredentialsNote": "Signing in exchanges the password for a session token that is kept in the Windows credential store under this source. The password itself is never saved. Removing the source removes its session.",
    "RemoteLibraryJellyfinSignInNeeded": "Sign in again: the saved session for this Jellyfin source is no longer valid.",
    "RemoteLibraryJellyfinSignIn": "Sign in",
    "RemoteLibraryJellyfinSignedIn": "Signed in",
    "RemoteLibraryJellyfinSignInRefused": "The server refused this user name or password.",
    "RemoteLibraryJellyfinSignOut": "Sign out",
    "RemoteLibraryJellyfinUnreadable": "The server answered with a list this app could not read.",
    "RemoteLibraryJellyfinNeedsTranscode": "This server will not send this file unmodified, so it cannot be played here. Playing it would need transcoding, which this app does not do.",
    "RemoteLibraryJellyfinMore": "Load more",
    "RemoteLibraryJellyfinOutOfServer": "The server offered an item outside this source's server. It was not opened.",
    "RemoteLibraryJellyfinKindShows": "Shows",
    "RemoteLibraryJellyfinKindMusicVideos": "Music videos",
    "RemoteLibraryJellyfinKindBooks": "Books",
    "RemoteLibraryJellyfinKindPhotos": "Photos",
    "RemoteLibraryJellyfinKindHomeVideos": "Home videos",
    "RemoteLibraryJellyfinKindMixed": "Mixed",
    "RemoteLibraryJellyfinKindGeneric": "Library",
}

ZH_CN = {
    "RemoteLibraryProtocolJellyfin": "Jellyfin",
    "RemoteLibraryJellyfinUrl": "服务器地址",
    "RemoteLibraryJellyfinUrlPlaceholder": "http://192.168.1.10:8096",
    "RemoteLibraryJellyfinInvalidUrl": "请输入 http 或 https 的 Jellyfin 服务器地址，例如 http://192.168.1.10:8096。地址里带用户名、口令、查询串或片段的不接受。",
    "RemoteLibraryJellyfinUser": "用户名",
    "RemoteLibraryJellyfinPassword": "口令",
    "RemoteLibraryJellyfinCredentialsNote": "登录会用口令换一个会话令牌，令牌保存在 Windows 凭据管理器中，按来源绑定。口令本身不会被保存。删除来源会一并删除它的会话。",
    "RemoteLibraryJellyfinSignInNeeded": "请重新登录：这个 Jellyfin 来源保存的会话已经失效。",
    "RemoteLibraryJellyfinSignIn": "登录",
    "RemoteLibraryJellyfinSignedIn": "已登录",
    "RemoteLibraryJellyfinSignInRefused": "服务器拒绝了这个用户名或口令。",
    "RemoteLibraryJellyfinSignOut": "退出登录",
    "RemoteLibraryJellyfinUnreadable": "服务器返回的列表无法解析。",
    "RemoteLibraryJellyfinNeedsTranscode": "这台服务器不会原样发送这个文件，因此无法在这里播放。播放它需要转码，本程序不做转码。",
    "RemoteLibraryJellyfinMore": "加载更多",
    "RemoteLibraryJellyfinOutOfServer": "服务器给出了此来源服务器之外的项目，未打开。",
    "RemoteLibraryJellyfinKindShows": "剧集",
    "RemoteLibraryJellyfinKindMusicVideos": "音乐视频",
    "RemoteLibraryJellyfinKindBooks": "图书",
    "RemoteLibraryJellyfinKindPhotos": "照片",
    "RemoteLibraryJellyfinKindHomeVideos": "家庭视频",
    "RemoteLibraryJellyfinKindMixed": "混合",
    "RemoteLibraryJellyfinKindGeneric": "媒体库",
}

ZH_TW = {
    "RemoteLibraryProtocolJellyfin": "Jellyfin",
    "RemoteLibraryJellyfinUrl": "伺服器位址",
    "RemoteLibraryJellyfinUrlPlaceholder": "http://192.168.1.10:8096",
    "RemoteLibraryJellyfinInvalidUrl": "請輸入 http 或 https 的 Jellyfin 伺服器位址，例如 http://192.168.1.10:8096。位址中帶使用者名稱、密碼、查詢字串或片段的概不接受。",
    "RemoteLibraryJellyfinUser": "使用者名稱",
    "RemoteLibraryJellyfinPassword": "密碼",
    "RemoteLibraryJellyfinCredentialsNote": "登入會用密碼換一個工作階段權杖，權杖保存在 Windows 認證管理員中，依來源綁定。密碼本身不會被儲存。刪除來源會一併刪除它的工作階段。",
    "RemoteLibraryJellyfinSignInNeeded": "請重新登入：這個 Jellyfin 來源儲存的工作階段已經失效。",
    "RemoteLibraryJellyfinSignIn": "登入",
    "RemoteLibraryJellyfinSignedIn": "已登入",
    "RemoteLibraryJellyfinSignInRefused": "伺服器拒絕了這個使用者名稱或密碼。",
    "RemoteLibraryJellyfinSignOut": "登出",
    "RemoteLibraryJellyfinUnreadable": "伺服器傳回的清單無法解析。",
    "RemoteLibraryJellyfinNeedsTranscode": "這台伺服器不會原樣傳送這個檔案，因此無法在這裡播放。播放它需要轉碼，本程式不做轉碼。",
    "RemoteLibraryJellyfinMore": "載入更多",
    "RemoteLibraryJellyfinOutOfServer": "伺服器提供了此來源伺服器之外的項目，未開啟。",
    "RemoteLibraryJellyfinKindShows": "影集",
    "RemoteLibraryJellyfinKindMusicVideos": "音樂影片",
    "RemoteLibraryJellyfinKindBooks": "圖書",
    "RemoteLibraryJellyfinKindPhotos": "相片",
    "RemoteLibraryJellyfinKindHomeVideos": "家庭影片",
    "RemoteLibraryJellyfinKindMixed": "混合",
    "RemoteLibraryJellyfinKindGeneric": "媒體庫",
}

DE = {
    "RemoteLibraryProtocolJellyfin": "Jellyfin",
    "RemoteLibraryJellyfinUrl": "Serveradresse",
    "RemoteLibraryJellyfinUrlPlaceholder": "http://192.168.1.10:8096",
    "RemoteLibraryJellyfinInvalidUrl": "Geben Sie eine http- oder https-Jellyfin-Serveradresse ein, zum Beispiel http://192.168.1.10:8096. Eine Adresse mit Benutzername, Kennwort, Abfrage oder Fragment wird nicht angenommen.",
    "RemoteLibraryJellyfinUser": "Benutzername",
    "RemoteLibraryJellyfinPassword": "Kennwort",
    "RemoteLibraryJellyfinCredentialsNote": "Die Anmeldung tauscht das Kennwort gegen ein Sitzungstoken, das im Windows-Anmeldeinformationsspeicher unter dieser Quelle liegt. Das Kennwort selbst wird nie gespeichert. Das Entfernen der Quelle entfernt ihre Sitzung.",
    "RemoteLibraryJellyfinSignInNeeded": "Bitte erneut anmelden: die gespeicherte Sitzung dieser Jellyfin-Quelle ist nicht mehr gültig.",
    "RemoteLibraryJellyfinSignIn": "Anmelden",
    "RemoteLibraryJellyfinSignedIn": "Angemeldet",
    "RemoteLibraryJellyfinSignInRefused": "Der Server hat diesen Benutzernamen oder dieses Kennwort abgelehnt.",
    "RemoteLibraryJellyfinSignOut": "Abmelden",
    "RemoteLibraryJellyfinUnreadable": "Der Server hat eine Liste geantwortet, die diese App nicht lesen konnte.",
    "RemoteLibraryJellyfinNeedsTranscode": "Dieser Server sendet die Datei nicht unverändert, daher kann sie hier nicht abgespielt werden. Zum Abspielen wäre Transkodierung nötig, die diese App nicht durchführt.",
    "RemoteLibraryJellyfinMore": "Mehr laden",
    "RemoteLibraryJellyfinOutOfServer": "Der Server bot ein Element außerhalb des Servers dieser Quelle an. Es wurde nicht geöffnet.",
    "RemoteLibraryJellyfinKindShows": "Serien",
    "RemoteLibraryJellyfinKindMusicVideos": "Musikvideos",
    "RemoteLibraryJellyfinKindBooks": "Bücher",
    "RemoteLibraryJellyfinKindPhotos": "Fotos",
    "RemoteLibraryJellyfinKindHomeVideos": "Heimvideos",
    "RemoteLibraryJellyfinKindMixed": "Gemischt",
    "RemoteLibraryJellyfinKindGeneric": "Bibliothek",
}

ES = {
    "RemoteLibraryProtocolJellyfin": "Jellyfin",
    "RemoteLibraryJellyfinUrl": "Dirección del servidor",
    "RemoteLibraryJellyfinUrlPlaceholder": "http://192.168.1.10:8096",
    "RemoteLibraryJellyfinInvalidUrl": "Escriba una dirección de servidor Jellyfin http o https, por ejemplo http://192.168.1.10:8096. No se acepta una dirección con usuario, contraseña, consulta o fragmento.",
    "RemoteLibraryJellyfinUser": "Nombre de usuario",
    "RemoteLibraryJellyfinPassword": "Contraseña",
    "RemoteLibraryJellyfinCredentialsNote": "Al iniciar sesión, la contraseña se cambia por un token de sesión que se guarda en el almacén de credenciales de Windows bajo este origen. La contraseña en sí nunca se guarda. Quitar el origen elimina su sesión.",
    "RemoteLibraryJellyfinSignInNeeded": "Inicie sesión de nuevo: la sesión guardada para este origen Jellyfin ya no es válida.",
    "RemoteLibraryJellyfinSignIn": "Iniciar sesión",
    "RemoteLibraryJellyfinSignedIn": "Sesión iniciada",
    "RemoteLibraryJellyfinSignInRefused": "El servidor rechazó este nombre de usuario o contraseña.",
    "RemoteLibraryJellyfinSignOut": "Cerrar sesión",
    "RemoteLibraryJellyfinUnreadable": "El servidor respondió con una lista que esta aplicación no pudo leer.",
    "RemoteLibraryJellyfinNeedsTranscode": "Este servidor no enviará el archivo sin modificarlo, así que no se puede reproducir aquí. Reproducirlo requeriría transcodificación, que esta aplicación no hace.",
    "RemoteLibraryJellyfinMore": "Cargar más",
    "RemoteLibraryJellyfinOutOfServer": "El servidor ofreció un elemento fuera del servidor de este origen. No se abrió.",
    "RemoteLibraryJellyfinKindShows": "Series",
    "RemoteLibraryJellyfinKindMusicVideos": "Videoclips",
    "RemoteLibraryJellyfinKindBooks": "Libros",
    "RemoteLibraryJellyfinKindPhotos": "Fotos",
    "RemoteLibraryJellyfinKindHomeVideos": "Vídeos caseros",
    "RemoteLibraryJellyfinKindMixed": "Mixto",
    "RemoteLibraryJellyfinKindGeneric": "Biblioteca",
}

FR = {
    "RemoteLibraryProtocolJellyfin": "Jellyfin",
    "RemoteLibraryJellyfinUrl": "Adresse du serveur",
    "RemoteLibraryJellyfinUrlPlaceholder": "http://192.168.1.10:8096",
    "RemoteLibraryJellyfinInvalidUrl": "Saisissez une adresse de serveur Jellyfin http ou https, par exemple http://192.168.1.10:8096. Une adresse contenant un nom d'utilisateur, un mot de passe, une requête ou un fragment est refusée.",
    "RemoteLibraryJellyfinUser": "Nom d'utilisateur",
    "RemoteLibraryJellyfinPassword": "Mot de passe",
    "RemoteLibraryJellyfinCredentialsNote": "La connexion échange le mot de passe contre un jeton de session conservé dans le gestionnaire d'identifiants Windows sous cette source. Le mot de passe lui-même n'est jamais enregistré. Supprimer la source supprime sa session.",
    "RemoteLibraryJellyfinSignInNeeded": "Reconnectez-vous : la session enregistrée pour cette source Jellyfin n'est plus valide.",
    "RemoteLibraryJellyfinSignIn": "Se connecter",
    "RemoteLibraryJellyfinSignedIn": "Connecté",
    "RemoteLibraryJellyfinSignInRefused": "Le serveur a refusé ce nom d'utilisateur ou ce mot de passe.",
    "RemoteLibraryJellyfinSignOut": "Se déconnecter",
    "RemoteLibraryJellyfinUnreadable": "Le serveur a répondu avec une liste que cette application n'a pas pu lire.",
    "RemoteLibraryJellyfinNeedsTranscode": "Ce serveur n'enverra pas ce fichier tel quel : il ne peut donc pas être lu ici. Sa lecture exigerait un transcodage, que cette application ne fait pas.",
    "RemoteLibraryJellyfinMore": "Charger plus",
    "RemoteLibraryJellyfinOutOfServer": "Le serveur a proposé un élément hors du serveur de cette source. Il n'a pas été ouvert.",
    "RemoteLibraryJellyfinKindShows": "Séries",
    "RemoteLibraryJellyfinKindMusicVideos": "Clips",
    "RemoteLibraryJellyfinKindBooks": "Livres",
    "RemoteLibraryJellyfinKindPhotos": "Photos",
    "RemoteLibraryJellyfinKindHomeVideos": "Vidéos personnelles",
    "RemoteLibraryJellyfinKindMixed": "Mixte",
    "RemoteLibraryJellyfinKindGeneric": "Bibliothèque",
}

JA = {
    "RemoteLibraryProtocolJellyfin": "Jellyfin",
    "RemoteLibraryJellyfinUrl": "サーバーのアドレス",
    "RemoteLibraryJellyfinUrlPlaceholder": "http://192.168.1.10:8096",
    "RemoteLibraryJellyfinInvalidUrl": "http または https の Jellyfin サーバーのアドレスを入力してください（例: http://192.168.1.10:8096）。ユーザー名・パスワード・クエリ・フラグメントを含むアドレスは受け付けません。",
    "RemoteLibraryJellyfinUser": "ユーザー名",
    "RemoteLibraryJellyfinPassword": "パスワード",
    "RemoteLibraryJellyfinCredentialsNote": "サインインするとパスワードはセッショントークンと交換され、そのトークンがこのソースの Windows 資格情報として保存されます。パスワード自体は保存されません。ソースを削除するとセッションも削除されます。",
    "RemoteLibraryJellyfinSignInNeeded": "もう一度サインインしてください。この Jellyfin ソースに保存されたセッションは無効になりました。",
    "RemoteLibraryJellyfinSignIn": "サインイン",
    "RemoteLibraryJellyfinSignedIn": "サインイン済み",
    "RemoteLibraryJellyfinSignInRefused": "サーバーがこのユーザー名またはパスワードを拒否しました。",
    "RemoteLibraryJellyfinSignOut": "サインアウト",
    "RemoteLibraryJellyfinUnreadable": "サーバーがこのアプリで解釈できない一覧を返しました。",
    "RemoteLibraryJellyfinNeedsTranscode": "このサーバーはファイルをそのまま送らないため、ここでは再生できません。再生にはトランスコードが必要ですが、このアプリは行いません。",
    "RemoteLibraryJellyfinMore": "さらに読み込む",
    "RemoteLibraryJellyfinOutOfServer": "このソースのサーバー外の項目が返されたため、開きませんでした。",
    "RemoteLibraryJellyfinKindShows": "シリーズ",
    "RemoteLibraryJellyfinKindMusicVideos": "ミュージックビデオ",
    "RemoteLibraryJellyfinKindBooks": "書籍",
    "RemoteLibraryJellyfinKindPhotos": "写真",
    "RemoteLibraryJellyfinKindHomeVideos": "ホームビデオ",
    "RemoteLibraryJellyfinKindMixed": "混在",
    "RemoteLibraryJellyfinKindGeneric": "ライブラリ",
}

KO = {
    "RemoteLibraryProtocolJellyfin": "Jellyfin",
    "RemoteLibraryJellyfinUrl": "서버 주소",
    "RemoteLibraryJellyfinUrlPlaceholder": "http://192.168.1.10:8096",
    "RemoteLibraryJellyfinInvalidUrl": "http 또는 https Jellyfin 서버 주소를 입력하세요(예: http://192.168.1.10:8096). 사용자 이름, 암호, 쿼리 또는 조각이 포함된 주소는 허용되지 않습니다.",
    "RemoteLibraryJellyfinUser": "사용자 이름",
    "RemoteLibraryJellyfinPassword": "암호",
    "RemoteLibraryJellyfinCredentialsNote": "로그인하면 암호가 세션 토큰으로 교환되고, 그 토큰이 이 원본의 Windows 자격 증명에 저장됩니다. 암호 자체는 저장되지 않습니다. 원본을 제거하면 세션도 제거됩니다.",
    "RemoteLibraryJellyfinSignInNeeded": "다시 로그인하세요. 이 Jellyfin 원본에 저장된 세션이 더 이상 유효하지 않습니다.",
    "RemoteLibraryJellyfinSignIn": "로그인",
    "RemoteLibraryJellyfinSignedIn": "로그인됨",
    "RemoteLibraryJellyfinSignInRefused": "서버가 이 사용자 이름 또는 암호를 거부했습니다.",
    "RemoteLibraryJellyfinSignOut": "로그아웃",
    "RemoteLibraryJellyfinUnreadable": "서버가 이 앱에서 읽을 수 없는 목록을 반환했습니다.",
    "RemoteLibraryJellyfinNeedsTranscode": "이 서버는 파일을 원본 그대로 보내지 않으므로 여기에서 재생할 수 없습니다. 재생하려면 트랜스코딩이 필요하지만 이 앱은 하지 않습니다.",
    "RemoteLibraryJellyfinMore": "더 불러오기",
    "RemoteLibraryJellyfinOutOfServer": "이 원본의 서버 밖 항목이 제공되어 열지 않았습니다.",
    "RemoteLibraryJellyfinKindShows": "시리즈",
    "RemoteLibraryJellyfinKindMusicVideos": "뮤직 비디오",
    "RemoteLibraryJellyfinKindBooks": "도서",
    "RemoteLibraryJellyfinKindPhotos": "사진",
    "RemoteLibraryJellyfinKindHomeVideos": "홈 비디오",
    "RemoteLibraryJellyfinKindMixed": "혼합",
    "RemoteLibraryJellyfinKindGeneric": "라이브러리",
}

RU = {
    "RemoteLibraryProtocolJellyfin": "Jellyfin",
    "RemoteLibraryJellyfinUrl": "Адрес сервера",
    "RemoteLibraryJellyfinUrlPlaceholder": "http://192.168.1.10:8096",
    "RemoteLibraryJellyfinInvalidUrl": "Введите адрес сервера Jellyfin по http или https, например http://192.168.1.10:8096. Адрес с именем пользователя, паролем, запросом или фрагментом не принимается.",
    "RemoteLibraryJellyfinUser": "Имя пользователя",
    "RemoteLibraryJellyfinPassword": "Пароль",
    "RemoteLibraryJellyfinCredentialsNote": "При входе пароль обменивается на токен сеанса, который хранится в диспетчере учётных данных Windows под этим источником. Сам пароль не сохраняется. Удаление источника удаляет его сеанс.",
    "RemoteLibraryJellyfinSignInNeeded": "Войдите снова: сохранённый сеанс этого источника Jellyfin больше не действителен.",
    "RemoteLibraryJellyfinSignIn": "Войти",
    "RemoteLibraryJellyfinSignedIn": "Выполнен вход",
    "RemoteLibraryJellyfinSignInRefused": "Сервер отклонил это имя пользователя или пароль.",
    "RemoteLibraryJellyfinSignOut": "Выйти",
    "RemoteLibraryJellyfinUnreadable": "Сервер вернул список, который это приложение не смогло прочитать.",
    "RemoteLibraryJellyfinNeedsTranscode": "Этот сервер не отдаст файл без изменений, поэтому здесь его нельзя воспроизвести. Для воспроизведения потребовалось бы транскодирование, а это приложение его не делает.",
    "RemoteLibraryJellyfinMore": "Загрузить ещё",
    "RemoteLibraryJellyfinOutOfServer": "Сервер предложил элемент вне сервера этого источника. Он не был открыт.",
    "RemoteLibraryJellyfinKindShows": "Сериалы",
    "RemoteLibraryJellyfinKindMusicVideos": "Клипы",
    "RemoteLibraryJellyfinKindBooks": "Книги",
    "RemoteLibraryJellyfinKindPhotos": "Фотографии",
    "RemoteLibraryJellyfinKindHomeVideos": "Домашнее видео",
    "RemoteLibraryJellyfinKindMixed": "Смешанное",
    "RemoteLibraryJellyfinKindGeneric": "Медиатека",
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
