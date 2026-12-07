using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;

namespace GIC.Editor
{
    /// <summary>经 Localization API 幂等补齐五语新键，不手改表 YAML、不覆盖已有翻译。</summary>
    public static class LobbyPresentationLocalization
    {
        [InitializeOnLoadMethod]
        private static void Schedule() => EditorApplication.delayCall += EnsureEntries;

        [MenuItem("Tools/TG/联机界面/补齐外观与房间本地化")]
        public static void EnsureEntries()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            var collection = LocalizationEditorSettings.GetStringTableCollection("UIText");
            if (collection == null) { Debug.LogWarning("[GIC.Lobby] UIText collection is not available yet."); return; }
            var shared = collection.SharedData;
            long nextId = shared.Entries.Count > 0 ? shared.Entries.Max(e => e.Id) + 1 : 1;
            bool dirty = false;
            foreach (string row in Rows)
            {
                var cells = row.Split('|');
                if (cells.Length != 6) throw new InvalidOperationException("Invalid lobby localization row: " + cells[0]);
                var key = shared.GetEntry(cells[0]);
                if (key == null) { key = shared.AddKey(cells[0], nextId++); dirty = true; }
                foreach (var table in collection.StringTables)
                {
                    int locale = Array.IndexOf(Locales, table.LocaleIdentifier.Code);
                    if (locale < 0 || table.GetEntry(key.Id) != null) continue;
                    table.AddEntry(key.Id, cells[locale + 1]);
                    EditorUtility.SetDirty(table);
                    dirty = true;
                }
            }
            if (!dirty) return;
            EditorUtility.SetDirty(shared);
            AssetDatabase.SaveAssets();
            Debug.Log("[GIC.Lobby] Added missing lobby/profile translations for five locales.");
        }

        private static readonly string[] Locales = { "zh-Hans", "zh-TW", "en", "ja", "ru" };
        private static readonly string[] Rows =
        {
            "Profile_Title|玩家资料|玩家資料|Player profile|プレイヤー情報|Профиль игрока",
            "Profile_Edit|更换头像与头像框|更換頭像與頭像框|Edit portrait & frame|アイコンとフレームを変更|Сменить аватар и рамку",
            "Profile_Hint|圆形玩家头像用于联机房间，不改变角色头像与战斗配置。|圓形玩家頭像用於連線房間，不改變角色頭像與戰鬥配置。|Your round portrait appears in multiplayer rooms. Character portraits and battle settings stay unchanged.|丸いアイコンはマルチルーム専用です。キャラクターのアイコンや戦闘設定は変わりません。|Круглый аватар виден в сетевой комнате. Портреты персонажей и настройки боя не меняются.",
            "Profile_EditAppearance|更换玩家外观|更換玩家外觀|Edit appearance|外観を変更|Изменить внешность",
            "Profile_AppearanceHint|头像、头像框与称号用于联机席位，不影响战斗配置。|頭像、頭像框與稱號用於連線席位，不影響戰鬥配置。|Your appearance and title are shown in the room, without affecting battle settings.|アイコン・フレーム・称号はルーム内に表示され、戦闘設定には影響しません。|Ваш облик и титул видны в комнате и не влияют на настройки боя.",
            "Profile_Titles|称号|稱號|Titles|称号|Титулы",
            "Profile_TitleHint|解锁角色后，可以佩戴该角色的称号。|解鎖角色後，可以佩戴該角色的稱號。|Unlock a character to equip their title.|キャラクターを解放すると、その称号を装着できます。|Откройте персонажа, чтобы выбрать его титул.",
            "Profile_Avatar|头像|頭像|Portraits|アイコン|Аватары",
            "Profile_Frame|头像框|頭像框|Frames|フレーム|Рамки",
            "Profile_Cancel|取消|取消|Cancel|キャンセル|Отмена",
            "Profile_Apply|保存外观|儲存外觀|Save appearance|外観を保存|Сохранить",
            "Profile_Frame_none|无框|無框|No frame|フレームなし|Без рамки",
            "Profile_Frame_traveler|旅途鎏金|旅途鎏金|Gilded journey|旅路の金彩|Золотой путь",
            "Profile_Frame_wind|风之诗|風之詩|Windward verse|風の詩|Песнь ветра",
            "Profile_Frame_tide|海潮回响|海潮迴響|Tidal echo|潮のこだま|Эхо прилива",
            "Profile_Frame_starlight|星轨|星軌|Star trail|星の軌跡|Звёздный след",
            "Coop_LobbyTitle|联机 · 战术对局|連線 · 戰術對局|Multiplayer · Tactical match|マルチ · 戦術対戦|Сетевая тактическая игра",
            "Coop_DiscoveryTitle|联机 · 寻找房间|連線 · 尋找房間|Multiplayer · Find a room|マルチ · ルームを探す|Сетевая игра · Комнаты",
            "Coop_LAN|局域网|區域網路|Local network|ローカル接続|Локальная сеть",
            "Coop_SameNetwork|与好友连接同一网络，即可发现房间；也可以添加 AI 进行对局。|與好友連接同一網路，即可發現房間；也可以新增 AI 進行對局。|Connect to the same local network to find friends. You can also play with AI.|同じネットワークのフレンドのルームを探せます。AIとの対戦も可能です。|Подключитесь к одной сети с друзьями или сыграйте с ИИ.",
            "Coop_Refresh|刷新房间|重新整理房間|Refresh rooms|ルームを更新|Обновить",
            "Coop_Join|加入房间|加入房間|Join room|参加する|Войти",
            "Coop_Full|房间已满|房間已滿|Room full|満員|Мест нет",
            "Coop_Battlefield|本局战场|本局戰場|Battlefield|今回の戦場|Поле боя",
            "Coop_MapRules|即时战术 · A / B 双小队|即時戰術 · A / B 雙小隊|Real-time tactics · Teams A / B|リアルタイム戦術 · A / B チーム|Тактика в реальном времени · A / B",
            "Coop_SeatsUnit|人|人| players|人| игроков",
            "Coop_Connection|房间连接地址|房間連線位址|Room address|接続先アドレス|Адрес комнаты",
            "Coop_CopyAddress|复制地址|複製位址|Copy address|コピー|Копировать",
            "Coop_AddressCopied|房间地址已复制|房間位址已複製|Room address copied|ルームのアドレスをコピーしました|Адрес комнаты скопирован",
            "Coop_Seats|对局席位|對局席位|Match seats|参加枠|Места в матче",
            "Coop_Readiness|已准备|已準備|Ready|準備完了|Готовы",
            "Coop_OpenSeat|开放席位|開放席位|Open seat|空き枠|Свободное место",
            "Coop_OpenSeatHint|等待加入 · 房主可点击添加 AI|等待加入 · 房主可點擊新增 AI|Waiting for players · Host can add AI|参加待ち · ホストはAIを追加可能|Ожидание · Хост может добавить ИИ",
            "Coop_ConfigHint|更换地图或战术配置后，需要重新准备；AI 自动就绪。|更換地圖或戰術配置後，需要重新準備；AI 自動就緒。|Map or tactical changes reset readiness. AI is always ready.|マップや戦術設定の変更後は再準備が必要です。AIは自動で準備完了になります。|После смены карты или тактики подтвердите готовность заново. ИИ готов автоматически.",
            "Coop_HostSeat|房主|房主|Host|ホスト|Хост",
            "Coop_AISeat|AI 棋手|AI 棋手|AI player|AIプレイヤー|Игрок ИИ",
            "Coop_AIPracticeTitle|演练棋手|演練棋手|Sparring Partner|演習棋士|Партнёр по тренировке",
            "Coop_AISettings|AI 设置|AI 設定|AI settings|AI設定|Настройки ИИ",
            "Coop_KickSeat|踢出|踢出|Kick|退出させる|Исключить",
            "Coop_RemindSeat|提醒|提醒|Remind|リマインド|Напомнить",
            "Coop_ReadyReminder|房主提醒你准备就绪。|房主提醒你準備就緒。|The host is waiting for you to ready up.|ホストから準備完了のリマインドです。|Ведущий просит подтвердить готовность.",
            "Coop_ReminderCooldown|刚刚提醒过，请稍后再试。|剛剛提醒過，請稍後再試。|Already reminded. Try again shortly.|リマインド済みです。少し待ってからお試しください。|Напоминание уже отправлено. Повторите чуть позже.",
            "Coop_ReminderSent|已发送准备提醒。|已傳送準備提醒。|Ready reminder sent.|準備完了のリマインドを送りました。|Напоминание о готовности отправлено.",
            "Coop_PlayerSeat|玩家|玩家|Player|プレイヤー|Игрок",
            "Coop_You|你|你|You|あなた|Вы",
            "Coop_Manage|管理|管理|Manage|管理|Настроить",
            "Coop_AutoReady|自动就绪|自動就緒|Auto-ready|自動準備|Автоготовность",
            "Coop_Ready|已准备|已準備|Ready|準備完了|Готов",
            "Coop_NotReady|未准备|未準備|Not ready|未準備|Не готов",
            "Coop_Prepare|准备就绪|準備就緒|Ready up|準備する|Готов",
            "Coop_CancelReady|取消准备|取消準備|Cancel ready|準備を解除|Не готов",
            "Coop_AllReady|全员准备就绪，可以开始对局|全員準備就緒，可以開始對局|Everyone is ready. Start the match!|全員準備完了。対戦を開始できます。|Все готовы. Можно начинать!",
            "Coop_NoUsableMap|没有可用战场，请检查地图配置|沒有可用戰場，請檢查地圖配置|No usable battlefield. Check the map configuration.|使用可能なマップがありません。設定を確認してください。|Нет доступного поля боя. Проверьте карту.",
            "Coop_InvalidSpawn|出生点已失效，请重新选择|出生點已失效，請重新選擇|A spawn point is unavailable. Choose another.|出現地点が無効です。選び直してください。|Точка появления недоступна. Выберите другую.",
            "Coop_PlayerLimitExceeded|当前人数超出战场容量|目前人數超出戰場容量|Too many players for this battlefield.|参加人数が戦場の上限を超えています。|Слишком много игроков для этой карты.",
            "Coop_SpawnConflict|出生点重复，请更换或选择随机|出生點重複，請更換或選擇隨機|Spawn points overlap. Change one or choose Random.|出現地点が重複しています。別の地点かランダムを選択してください。|Точки появления совпадают. Смените их или выберите случайные.",
            "Coop_ColorConflict|玩家颜色重复，请选择不同颜色|玩家顏色重複，請選擇不同顏色|Players share a color. Choose distinct colors.|プレイヤーの色が重複しています。別の色を選択してください。|Цвета игроков совпадают. Выберите разные цвета.",
            "Coop_NeedTwoTeams|至少需要两名分属 A / B 小队的玩家，也可以添加 AI|至少需要兩名分屬 A / B 小隊的玩家，也可以新增 AI|Add at least two players across teams A and B. AI counts too.|A・B両チームに最低1人ずつ必要です。AIも追加できます。|Нужны игроки в обеих командах A и B. Можно добавить ИИ.",
            "Coop_TeamLimit|本模式仅支持 A / B 两支小队|本模式僅支援 A / B 兩支小隊|This mode supports only teams A and B.|このモードではA・Bの2チームのみ使用できます。|В этом режиме доступны только команды A и B.",
            "Coop_NotAllReady|等待所有玩家准备就绪|等待所有玩家準備就緒|Waiting for every player to ready up.|全プレイヤーの準備を待っています。|Ожидание готовности всех игроков.",
            "Coop_RoomBrowser|寻找房间|尋找房間|Find a room|ルームを探す|Поиск комнаты",
            "Coop_LanRooms|局域网房间|區域網路房間|LAN rooms|ローカルルーム|Комнаты в локальной сети",
            "Coop_ScanRooms|正在寻找房间…|正在尋找房間…|Looking for rooms…|ルームを検索中…|Поиск комнат…",
            "Coop_NoLanRooms|未找到可加入的房间|未找到可加入的房間|No rooms found|参加できるルームがありません|Комнаты не найдены",
            "Coop_Tactics|即时战术|即時戰術|Real-time tactics|リアルタイム戦術|Тактика в реальном времени",
            "Coop_ChangeBattlefield|更换战场|更換戰場|Change map|戦場を変更|Сменить карту",
            "Coop_TeamRuleLabel|A / B 双小队|A / B 雙小隊|Teams A / B|A / B チーム|Команды A / B",
            "Coop_TeamChoices|A / B 或独立|A / B 或獨立|A / B or Solo|A / B またはソロ|А / Б или соло",
            "Coop_IndependentTeam|独立|獨立|Solo|ソロ|Соло",
            "Coop_InvalidTeamChoice|小队选项无效，请选 A、B 或独立|小隊選項無效，請選 A、B 或獨立|Choose team A, team B, or Solo.|A・B・ソロから選んでください。|Выберите команду A, B или соло.",
            "Coop_NeedOpponents|至少需要两名来自不同队伍的玩家，可添加 AI|至少需要兩名來自不同隊伍的玩家，可新增 AI|At least two opposing players are needed. You can add AI.|異なるチームのプレイヤーが2人以上必要です。AIも追加できます。|Нужны хотя бы два игрока из разных команд. Можно добавить ИИ.",
            "Coop_GuestReadiness|来宾已准备|來賓已準備|Guests ready|ゲストの準備|Гости готовы",
            "Coop_GuestsNeedReady|等待来宾准备就绪|等待來賓準備就緒|Waiting for guests to ready up.|ゲストの準備を待っています。|Ожидание готовности гостей.",
            "Coop_GuestResetReady|更换战场或战术设置后，来宾需重新准备。|更換戰場或戰術設定後，來賓需重新準備。|Guests must ready up again after map or tactics changes.|戦場や戦術設定を変更すると、ゲストは再準備が必要です。|После смены карты или тактики гости подтверждают готовность заново.",
            "Coop_ReadyNotRequired|无需准备|無需準備|Not required|準備不要|Не требуется",
            "Coop_ReadyToLaunch|可以开始对局|可以開始對局|Ready to start|対戦を開始できます|Можно начать матч",
            "Coop_WaitForHostStart|等待房主开始|等待房主開始|Waiting for the host to start|ホストの開始を待っています|Ожидание запуска матча ведущим",
            "Coop_LaunchRosterChanged|房间成员已变化，请确认后重试|房間成員已變更，請確認後重試|The roster changed. Check the room and try again.|参加者が変わりました。確認してもう一度お試しください。|Состав комнаты изменился. Проверьте его и попробуйте снова.",
            "Coop_SeatColor|颜色|顏色|Color|色|Цвет",
            "Coop_MapPreview|战术图|戰術圖|Tactical map|戦術マップ|Карта боя",
            "Coop_MapCover|封面|封面|Cover|カバー|Обложка",
            "Coop_CoverLoading|正在加载封面…|正在載入封面…|Loading cover…|カバーを読み込み中…|Загрузка обложки…",
            "Coop_MapLand|陆地|陸地|Land|陸地|Суша",
            "Coop_MapWater|水域|水域|Water|水域|Вода",
            "Coop_ReadyArea|准备区|準備區|Ready area|準備エリア|Зона подготовки",
            "Coop_SeatSettings|席位设置|席位設定|Seat settings|席の設定|Настройки места",
            "Coop_SeatStatus|准备状态|準備狀態|Readiness|準備状況|Готовность",
            "Coop_LANShort|局域网|區網|LAN|LAN|LAN",
            "Coop_LaunchStatus|对局提示|對局提示|Match status|対戦状況|Статус матча",
            "Coop_WaitHost|全员已准备，等待房主开始|全員已準備，等待房主開始|Everyone is ready. Waiting for the host.|準備完了。ホストの開始を待っています。|Все готовы. Ожидание хозяина.",
            "SpawnPosition|出生点|出生點|Spawn|出現地点|Точка старта",
            "Color|玩家颜色|玩家顏色|Player color|プレイヤーの色|Цвет игрока",
            "Team|小队|小隊|Team|チーム|Команда",
        };
    }
}
