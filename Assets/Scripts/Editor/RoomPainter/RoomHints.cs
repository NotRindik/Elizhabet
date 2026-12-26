public static class RoomHints
{
    public static string Text(bool erase, bool line)
    {
        if (RoomPaint.Tab == RoomTab.Layers) return "Слои: выбери слой в окне Room Painter";
        if (erase) return RoomPaint.Tab == RoomTab.Cables ? "Ластик: клик по проводу" : "Ластик: сотрётся то, что в красном   ·   [ ] размер";
        if (RoomPaint.Mixing && RoomPaint.CanMix && RoomPaint.Mix.Count == 0) return "Своя россыпь: отметь картинки в окне Room Painter";
        if (RoomPaint.Mode == RoomMode.Hand)
            return RoomPaint.Tab switch
            {
                RoomTab.Walls => "Рука: тащи рисунок   ·   X отразить   ·   Delete удалить   ·   I взять в кисть",
                RoomTab.Cables => "Рука: жёлтые точки — концы, голубая — провисание   ·   сам провод можно тащить   ·   Delete удалить   ·   I взять в кисть",
                RoomTab.Edges => "Края: выбери кисть (B)",
                _ => "Рука: тащи предмет, ещё клик — взять тот, что под ним   ·   Shift добавить   ·   X отразить   ·   G на пол   ·   I взять в кисть"
            };
        return RoomPaint.Tab switch
        {
            RoomTab.Cables when line => "Провод: клик — второй конец   ·   с Shift тянется дальше   ·   Esc отмена",
            RoomTab.Cables => "Провод: клик — первый конец   ·   Ctrl стереть   ·   V рука",
            RoomTab.Edges => "Края: рисуй по краю стены   ·   Ctrl стереть   ·   [ ] размер",
            RoomTab.Lights when RoomPaint.Beam => "Луч: тяни от окна или лампы туда, куда светит",
            RoomTab.Walls when !RoomScene.WallAt(RoomPaintTool.Cursor) => RoomPaint.WallTarget ? "Здесь нет стены «" + RoomPaint.WallTarget.name + "»: рисунок не встанет" : "Здесь нет стены: рисунок не встанет",
            _ when RoomPaint.Scatter && RoomPaint.Mixing => "Своя россыпь: сыплются только отмеченные картинки   ·   Ctrl стереть   ·   [ ] размер   ·   V рука",
            _ when RoomPaint.Scatter => "Россыпь: рисуй, предметы встанут сами   ·   Ctrl стереть   ·   [ ] размер   ·   V рука",
            _ => "Штамп: клик ставит, с зажатой кнопкой можно подвинуть   ·   X отразить   ·   Shift " + (RoomPaint.Magnet ? "не прилипать" : "прилипнуть") + "   ·   Ctrl стереть   ·   V рука"
        };
    }
}
