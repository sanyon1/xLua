using UnityEngine;
using System.Collections;
using XLua;

namespace XLuaTest
{
    public class SignatureLoaderTest : MonoBehaviour
    {
        public static string PUBLIC_KEY = "BgIAAACkAABSU0ExAAQAAAEAAQBVDDC5QJ+0uSCJA+EysIC9JBzIsd6wcXa+FuTGXcsJuwyUkabwIiT2+QEjP454RwfSQP8s4VZE1m4npeVD2aDnY4W6ZNJe+V+d9Drt9b+9fc/jushj/5vlEksGBIIC/plU4ZaR6/nDdMIs/JLvhN8lDQthwIYnSLVlPmY1Wgyatw==";

        // Use this for initialization
        void Start()
        {
            LuaEnv luaenv = new LuaEnv();
            // SignatureLoader checks what another loader found. The signed files are binary, so
            // they are .bytes files in Resources (Unity keeps every byte of those); the sources
            // and the keys are in otherfiles.
            luaenv.AddLoader(new SignatureLoader(PUBLIC_KEY, new ResourcesLuaLoader()));
            luaenv.DoString(@"
            require 'signatured1'
            require 'signatured2'
        ");
            luaenv.Dispose();
        }

        // Update is called once per frame
        void Update()
        {

        }
    }
}
