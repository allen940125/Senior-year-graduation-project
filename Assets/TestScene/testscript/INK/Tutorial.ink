// 新手教學與前期主線總劇本（單一檔案，透過 knotName 分段呼叫）
// Addressable 路徑：INK/Tutorial（DialogueDatabase Id: 3001）
// 立繪站位規範：操作角色在左（left protagonist），敵方／剪影在右（right boss5_silhouette / aegis / dextra）
// 輪到無立繪的「玩家／旁白」說話時，場上立繪會自動壓暗保留。
-> step1_envelope

// ==========================================
// 開場：黑畫面與信封訊息
// ==========================================
=== step1_envelope ===
# synopsis: 收到同事寄來的挑戰訊息與遊戲執行檔。
# bg: black
# relic: envelope
# speaker: ？？？
「我賭你沒辦法用我想不到的方法通關。」
# bg: black
# speaker: 大中天
訊息只有這一行，並附上了一個遊戲執行檔。
寄件人是坐在隔壁的同事，他經常送我糖吃，說幹這行要隨時補充葡萄糖。
偶爾也會請我吃飯，有時候下班會一起出去玩。
原本只覺得我們是普通同事……現在看起來他滿懂我的。
-> END

// ==========================================
// 新手教學戰鬥：可操作角色與第五隻 BOSS 剪影留言
// ==========================================
=== step2_intro_silhouette ===
# synopsis: 可操作角色登場，並轉達來自作者的留言。
# bg: none
# speaker: Myosotis
# portrait: center protagonist
# event: protagonist_bow
歡迎來到本作品，我是您的可操作角色。在開始遊戲前，有一則來自作者的留言。
# speaker: ？？？
# portrait: center none
你果然來玩了。那也不說廢話了。想個出人意料的方法通關吧。
改數值、改通關判定、改回報。可不要用這種爛招喔。
如果你能用我沒想到的方法通關，下次午飯我請。
# portrait: center none
# speaker: Myosotis
# portrait: center protagonist
接下來，會由我來對您進行新手教學。
-> END

// ==========================================
// 木人樁教學（敵人先動 ※ 版）
// ==========================================
=== step3_dummy_spawn ===
# synopsis: 木人樁出現，先躲避敵人的第一波攻擊。
# speaker: Myosotis
# portrait: center protagonist
他就是你要打敗的敵人，請利用W(往前)A(往左)S(往後)D(往右)躲避他的攻擊。
-> END

=== step4_player_turn_hint ===
# synopsis: 躲避攻擊後輪到玩家行動，準備點擊攻擊按鈕。
# speaker: Myosotis
# portrait: center protagonist
當你成功躲避攻擊後，邊框會變色，藍色是你的回合，粉色是敵人的回合。敵人回合你不能進行操作。
他就是你的敵人，請按下攻擊。
-> END

=== step5_after_first_attack ===
# synopsis: 完成基本操作教學後，玩家打開管理員提示修改遊戲準備速通。
# speaker: Myosotis
# portrait: center protagonist
每次你行動，回合轉換提示會變色，接著會輪到敵人行動。
以上就是全部的操作了，接下來，請您使用作者沒想到的方式通關吧。
# speaker: 大中天
# portrait: dim
# relic: task_manager
回合制遊戲嗎……既然如此。
改好了，我真是天才，而且最重要的是——
外觀根本沒變。
接下來就是要速通這款遊戲了。
-> END

// ==========================================
// 第一隻 BOSS：AEGIS 戰鬥與戰敗演出
// ==========================================
=== step6_antivirus_appear ===
# synopsis: 木人樁死亡後，AEGIS（第一隻 BOSS）現身並啟動 debug 模式。
# speaker: AEGIS
# portrait: center aegis
警告！偵測到未知更動，啟動debug模式。
# speaker: 大中天
# portrait: dim
果然那白癡會防阿。
-> END

=== step7_ui_transformed ===
# synopsis: UI 第一次轉變成 3D 物件，玩家準備使用拖曳與旋轉功能。
# speaker: 大中天
哈哈，總算能用我天才的改動了。
不過也不確定好不好用，總之是先寫了拖曳和旋轉的功能。不好用再改好了。
-> END

// 相容舊呼叫名稱：導向戰敗前半段
=== step8_boss_defeated ===
-> step8a_aegis_defeated

=== step8a_aegis_defeated ===
# synopsis: 擊敗 AEGIS 時，系統啟動封鎖程序並完成任務。
# speaker: AEGIS
# portrait: center aegis
錯誤，系統無法順利執行。
啟動封鎖程序。
# speaker: 大中天
# portrait: dim
封鎖？第一次聽到這種debug法。
# speaker: AEGIS
# portrait: center aegis
任務……完成。
-> END

=== step8b_after_aegis_death ===
# synopsis: AEGIS 死亡後，玩家發現自身狀態數據的修改權限被鎖住。
# speaker: 大中天
……
靠，他鎖我權限？我改不了自身狀態數據了。
……而且要解開權限比改他遊戲本身code還難是三小？
……那我要怎麼恢復UI？有些沒變成物件比較好用欸。
算了，走一步看一步吧。
-> END

// ==========================================
// 第一次探索場景：商店與充電樁教學
// ==========================================
=== step9_explore_shop_intro ===
# synopsis: 進入探索場景發現商店。
# speaker: 大中天
有商店欸。
-> END

=== step10_explore_shop_open ===
# synopsis: 打開商店後決定把恢復 UI 的程式碼寫在商店裡。
# speaker: 大中天
對了，把恢復UI的code寫在這邊就好了。
-> END

=== step11_explore_shop_price ===
# synopsis: 商店選項增加恢復 UI 後設定價格。
# speaker: 大中天
價格就先隨便填一個數好了。大不了之後再改掉。
-> END

=== step12a_explore_after_shop ===
# synopsis: 關掉商店後尋找前往下一關的方法。
# speaker: 大中天
要怎麼去下一關呢？
-> END

=== step12b_explore_spot_charger ===
# synopsis: 注意到探索場景裡的充電樁。
# speaker: 大中天
看起來應該是那個了，畢竟這地方也只有兩個東西。
-> END

=== step13_explore1_charger ===
# synopsis: 坐上充電樁準備前往下一關，想起寫遊戲的同事。
# speaker: 大中天
我都不知道她還會寫遊戲。
下次見面再找他聊遊戲吧。
-> END

// ==========================================
// 第二隻 BOSS：Dextra 戰鬥與戰敗演出
// ==========================================
=== step14_dextra_appear ===
# synopsis: 第二隻 BOSS Dextra 登場並向玩家宣戰。
# speaker: Dextra
# portrait: center dextra
既然你來到這裡，想必你已經突破AEGIS了吧！
我可是比AEGIS強很多，你要小心點喔！
# speaker: 大中天
# portrait: dim
竟然有這種角色嗎？沒想到她會把這種形象做進遊戲裡呢。
-> END

=== step15a_dextra_defeated ===
# synopsis: 擊敗 Dextra 時，Dextra 幫助玩家並叮囑不要讓她失望。
# speaker: Dextra
# portrait: center dextra
沒想到你這麼厲害。
但是你這樣下去不行的，就讓我大發慈悲幫幫你吧。
# event: dextra_buff
你不要讓她失望喔。
-> END

=== step15b_after_dextra_death ===
# synopsis: Dextra 死亡後，玩家思考自己是否還算用她想不到的方式通關。
# speaker: 大中天
……讓她失望？她覺得我一定能用她想不到的方式通關？
……我現在還算是在用她想不到的方式通關嗎？
-> END

// ==========================================
// 第二次探索場景：坐上充電樁回想糖果
// ==========================================
=== step16_explore2_charger ===
# synopsis: 坐上充電樁時回想起 Dextra 丟出的糖果正是同事平時送的糖。
# speaker: 大中天
我現在才想起來。
剛剛那個BOSS丟出來的糖，好像是平常她會送我的糖。
甜甜的，吃完後味道會留在嘴裡好長一段時間。
……下次見到她問她哪裡買的好了。
-> END
