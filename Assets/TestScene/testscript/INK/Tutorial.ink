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
#relic_before: new_message
# bg: black
# relic_before: envelope
# speaker: ？？？
「我賭你沒辦法用我想不到的方法通關。」
# bg: black
# speaker: 
訊息只有這一行，並附上了一個遊戲執行檔。
雖然平常滿常聊天的，不過之前只以為是單純的前後輩。
現在看起來她還滿懂我的。
-> END

// ==========================================
// 新手教學戰鬥：可操作角色與第五隻 BOSS 剪影留言
// ==========================================
=== step2_intro_silhouette ===
# synopsis: 可操作角色登場，並轉達來自作者的留言。
# bg: none
# speaker: 
# event: protagonist_bow
歡迎來玩README，在開始遊戲前，有一則來自作者的留言。
# speaker: ？？？
# portrait: center none
啊！妳果然來玩了！
那也就不廢話了，不然妳一定會跳過吧？
如果能用我沒想到的方法通關，下次午飯我請客！
成功通關的話，還會跟妳講一個小秘密喔！
對了！不要改數值或是改回報喔！
我在最後等妳！
# portrait: center none
# speaker: 
接下來，將進行新手教學。
-> END

// ==========================================
// 木人樁教學（敵人先動 ※ 版）
// ==========================================
=== step3_dummy_spawn ===
# synopsis: 木人樁出現，先躲避敵人的第一波攻擊。
# speaker: 
回合會從敵人的攻擊開始，請使用W A S D和shift閃避敵人的攻擊。
-> END

=== step4_player_turn_hint ===
# synopsis: 躲避攻擊後輪到玩家行動，準備點擊攻擊按鈕。
# speaker:
每次回合切換時，會有文字跳出來提醒您。
輪到您的回合了，請按下攻擊。
-> END

=== step5_after_first_attack ===
# synopsis: 完成基本操作教學後，玩家打開管理員提示修改遊戲準備速通。
# speaker:
其他的功能請自行體驗，祝您順利通關。
# speaker: Aster
# portrait: center protagonist
回合制遊戲嗎？那麼……
# relic_before: task_manager
#spotlight: rotate
嗯。改好了，比起平常的工作還是太輕鬆了。
那麼，為了午餐就讓我速戰速決吧。
-> END

// ==========================================
// 第一隻 BOSS：AEGIS 戰鬥與戰敗演出
// ==========================================
=== step6_antivirus_appear ===
# synopsis: 木人樁死亡後，AEGIS（第一隻 BOSS）現身並啟動 debug 模式。
# speaker: AEGIS
# portrait: center aegis
警告！偵測到未知更動，啟動debug模式。
# speaker: Aster
# portrait: center protagonist
果然不會那麼簡單啊。
-> END

=== step7_ui_transformed ===
# synopsis: UI 第一次轉變成 3D 物件，玩家準備使用拖曳與旋轉功能。
# speaker: Aster
# portrait: center protagonist
UI只能點擊也太無趣了吧？
你絕對想不到我會改變UI吧？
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
# speaker: Aster
# portrait: center protagonist
封鎖？第一次聽到這種debug法。
# speaker: AEGIS
# portrait: center aegis
任務……完成。
-> END

=== step8b_after_aegis_death ===
# synopsis: AEGIS 死亡後，玩家發現自身狀態數據的修改權限被鎖住。
# speaker: Aster
# portrait: center protagonist
……
# relic_before: task_manager
權限被鎖住了？
……沒辦法直接改回來了，她的程式功力提升了這麼多？
哈哈，真不錯。也不枉費教了她這麼多。
這種程度的挑戰我就接下吧。讓你看看前輩的實力。
-> END

// ==========================================
// 第一次探索場景：商店與充電樁教學
// ==========================================
=== step9_explore_shop_intro ===
# synopsis: 進入探索場景發現商店。
# speaker: Aster
# portrait: center protagonist
商店……
和那是什麼？充電樁？
-> END

=== step10_explore_shop_open ===
# synopsis: 打開商店後決定把恢復 UI 的程式碼寫在商店裡。
# speaker: Aster
# portrait: center protagonist
對了，把恢復UI的code寫在這邊就好了。
-> END

=== step11_explore_shop_price ===
# synopsis: 商店選項增加恢復 UI 後設定價格。
# speaker: Aster
# portrait: center protagonist
價格就先隨便填一個數好了。大不了之後再改掉。
-> END

=== step12a_explore_after_shop ===
# synopsis: 關掉商店後尋找前往下一關的方法。
# speaker: Aster
# portrait: center protagonist
要怎麼去下一關呢？
-> END

=== step12b_explore_spot_charger ===
# synopsis: 注意到探索場景裡的充電樁。
# speaker: Aster
# portrait: center protagonist
看起來應該是那個了，畢竟這地方也只有兩個東西。
-> END

=== step13_explore1_charger ===
# synopsis: 坐上充電樁準備前往下一關，想起寫遊戲的同事。
# speaker: Aster
# portrait: center protagonist
沒想到遊戲竟然會是共同愛好，還以為她不怎麼喜歡遊戲。
下次見面多和她聊聊遊戲吧。
-> END

// ==========================================
// 第二隻 BOSS：Dextra 戰鬥與戰敗演出
// ==========================================
=== step14_dextra_appear ===
# synopsis: 第二隻 BOSS Dextra 登場並向玩家宣戰。
# speaker: Dextra
# portrait: center dextra
既然你來到這裡，想必你已經突破AEGIS了吧！
我可是比AEGIS強很多，小心點喔！
# speaker: Aster
# portrait: center protagonist
竟然有蘿莉角色嗎？
-> END

=== step15a_dextra_defeated ===
# synopsis: 擊敗 Dextra 時，Dextra 幫助玩家並叮囑不要讓她失望。
# speaker: Dextra
# portrait: center dextra
妳還挺厲害的嘛！
不過只有這樣還走不到最後喔，我就好心幫幫妳吧。
# event: dextra_buff
這樣就可以了。
好了，快走快走。她可是等妳很久了。
-> END

=== step15b_after_dextra_death ===
# synopsis: Dextra 死亡後，玩家質疑起通關速度
# speaker: Aster
# portrait: center protagonist
等很久？是覺得能多快速通關啊？
-> END

// ==========================================
// 第二次探索場景：坐上充電樁回想糖果
// ==========================================
=== step16_explore2_charger ===
# synopsis: 坐上充電樁時回想起 Dextra 丟出的糖果正是同事平時送的糖。
# speaker: 「」
現在才想起來。
剛剛那個BOSS丟出來的糖，很像是平常她送的糖。
最近都沒怎麼收到了，記得吃起來甜甜的，味道會在嘴裡停留很久。
……下次見到她問問是那裡買的好了。
-> END
