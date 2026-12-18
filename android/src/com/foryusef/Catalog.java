package com.foryusef;

import com.foryusef.littleknight.LittleKnightGame;
import com.foryusef.littlepilot.PilotGame;
import com.foryusef.littlesailor.SailorGame;

/** Every game on the menu, in order. */
final class Catalog {
    static final GameInfo[] ALL = {
        LittleKnightGame.INFO,
        PilotGame.INFO,
        SailorGame.INFO,
        // next game goes here
    };

    private Catalog() { }
}
