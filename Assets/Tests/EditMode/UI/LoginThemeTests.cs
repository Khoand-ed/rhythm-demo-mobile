using NUnit.Framework;
using UI.Sub;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// 登录界面换肤后仍要成立的事 / What the Promuse theme (Arknights/UI Theme) must leave true on the login
// screen: a button locked while its request is in flight looks locked, the footer names the version
// this build really is, and the sign-in field asks for what the server signs in with.
public class LoginThemeTests
{
    private const string LoginPrefabPath = "Assets/Arknights/Resources/Prefab/UI/LoginUI.prefab";

    private static LoginUI Login()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(LoginPrefabPath);
        Assert.IsNotNull(prefab, LoginPrefabPath);
        return prefab.GetComponent<LoginUI>();
    }

    [Test]
    public void ButtonsTheScreenLocks_LookLocked()
    {
        LoginUI ui = Login();
        foreach (Button button in new[] { ui.home_start, ui.home_logout, ui.login_enter, ui.login_back,
                                          ui.register_enter, ui.register_back, ui.name_confirm })
        {
            Assert.AreEqual(Selectable.Transition.ColorTint, button.transition, button.name);
            Assert.IsNotNull(button.targetGraphic, button.name + " has a graphic to tint");
            Assert.AreNotEqual(button.colors.normalColor, button.colors.disabledColor, button.name);
        }
    }

    [Test]
    public void VersionMark_IsLinked_AndNamesNoVersionItself()
    {
        LoginUI ui = Login();
        Assert.IsNotNull(ui.versionMark, "LoginUI.versionMark - run Arknights/UI Theme/Reset Promuse Theme To Default");
        StringAssert.DoesNotMatch(@"\d", ui.versionMark.text, "LoginUI writes the version when it opens");
    }

    [Test]
    public void ServerBadgePlate_IsLinked_SoProductionHidesItWithItsText()
    {
        LoginUI ui = Login();
        Transform plate = ui.serverBadge.transform.parent.Find("PersonaServerBadgeBg");
        Assert.IsNotNull(plate, "the badge's plate");
        Assert.AreSame(plate.gameObject, ui.serverBadgePlate, "LoginUI.serverBadgePlate - run Arknights/UI Theme/Reset Promuse Theme To Default");
    }

    [Test]
    public void SignInField_AsksForAUsername()
    {
        Text placeholder = Login().login_userName.placeholder as Text;
        Assert.IsNotNull(placeholder);
        Assert.AreEqual("USERNAME", placeholder.text);
    }
}
