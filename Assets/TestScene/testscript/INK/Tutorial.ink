// 新手教學總劇本（單一檔案，透過 knotName 分段呼叫）
// Addressable 路徑：INK/Tutorial（DialogueDatabase Id: 3001）
-> step1_envelope

=== step1_envelope ===
# synopsis: 收到同事寄來的挑戰訊息與遊戲執行檔。
# bg: black
# relic: envelope
# speaker: 旁白
「我賭你沒辦法用我想不到的方法通關。」訊息只有這一行，並附上了一個遊戲執行檔。
寄件人是坐在隔壁的同事，他經常送我糖吃，說幹這行要隨時補充葡萄糖。
偶爾也會請我吃飯，有時候下班會一起出去玩。
原本只覺得我們是普通同事……現在看起來他滿懂我的。
-> END

=== step2_intro_silhouette ===
# synopsis: 可操作角色登場，並轉達來自作者的留言。
# bg: none
# speaker: 操作角色
歡迎來到本作品，我是您的可操作角色。在開始遊戲前，有一則來自作者的留言。
# speaker: ？？？
# portrait: center boss5_silhouette
你果然來玩了。那也不說廢話了。想個出人意料的方法通關吧。
改數值、改通關判定、改回報。可不要用這種爛招喔。
如果你能用我沒想到的方法通關，下次午飯我請。
# portrait: center none
# speaker: 操作角色
接下來，會由我來對您進行新手教學。
-> END

=== step3_dummy_spawn ===
# synopsis: 木人樁出現，先躲避敵人的第一波攻擊。
# speaker: 操作角色
他就是你要打敗的敵人，請躲避他的攻擊。
-> END

=== step4_player_turn_hint ===
# synopsis: 躲避攻擊後輪到玩家行動，準備點擊攻擊按鈕。
# speaker: 操作角色
當你成功躲避攻擊後，回合轉換提示會變色，就可以輪到你行動了。請按下攻擊。
-> END

=== step5_after_first_attack ===
# synopsis: 完成基本操作教學後，玩家打開工作管理員修改遊戲。
# speaker: 操作角色
每次你行動，回合轉換提示會變色，接著會輪到敵人行動。
以上就是全部的操作了，接下來，請您使用作者沒想到的方式通關吧。
# speaker: 玩家
回合制遊戲嗎……既然如此。
# relic: task_manager
改好了，我真是天才，而且最重要的是——
外觀根本沒變。
接下來就是要速通這款遊戲了。
-> END

=== step6_antivirus_appear ===
# synopsis: 木人樁死亡後，除錯軟體（第一隻 BOSS）現身並啟動 debug 模式。
# speaker: 除錯軟體
警告！偵測到未知更動，啟動debug模式。
# speaker: 玩家
果然那傢伙會防阿。
-> END

=== step7_ui_transformed ===
# synopsis: UI 第一次轉變成 3D 物件，玩家準備使用拖曳與旋轉功能。
# speaker: 玩家
哈哈，總算能用我天才的改動了。
不過也不確定好不好用，總之是先寫了拖曳和旋轉的功能。不好用再改好了。
-> END

=== step8_boss_defeated ===
# synopsis: 擊敗除錯軟體後，系統啟動封鎖程序鎖住玩家的修改權限。
# speaker: 除錯軟體
錯誤，系統無法順利執行。
啟動封鎖程序。
# speaker: 玩家
封鎖？第一次聽到這種debug法。
……
……
靠，他鎖我權限？我改不了自身狀態數據了。
……而且要解開權限比改他遊戲本身code還難是三小？
……那我要怎麼恢復UI？有些沒變成物件比較好用欸。
算了，走一步看一步吧。
-> END

=== step9_explore_shop_intro ===
# synopsis: 進入探索場景發現商店。
# speaker: 玩家
有商店欸。
-> END

=== step10_explore_shop_open ===
# synopsis: 打開商店後決定把恢復 UI 的程式碼寫在商店裡。
# speaker: 玩家
對了，把恢復UI的code寫在這邊就好了。
-> END

=== step11_explore_shop_price ===
# synopsis: 商店選項增加恢復 UI 後設定價格。
# speaker: 玩家
價格就先隨便填一個數好了。大不了之後再改掉。
-> END
